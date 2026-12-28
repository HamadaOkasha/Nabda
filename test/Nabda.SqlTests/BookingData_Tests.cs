using Abp.Timing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Scheduling;
using Nabda.Timing;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class BookingData_Tests : BookingSqlTestBase
{
    public BookingData_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Theory]
    [InlineData(AppointmentStatus.Pending, true)]
    [InlineData(AppointmentStatus.Confirmed, true)]
    [InlineData(AppointmentStatus.Completed, true)]
    [InlineData(AppointmentStatus.ReschedulingPending, false)]
    [InlineData(AppointmentStatus.CancelledByDoctor, false)]
    [InlineData(AppointmentStatus.CancelledByPatient, false)]
    [InlineData(AppointmentStatus.NoShow, false)]
    public async Task The_Index_Should_Keep_A_Start_Time_Only_For_These_Statuses(AppointmentStatus status, bool keeps)
    {
        var clinic = await CreateClinicAsync();
        await AddRowAsync(clinic, At(Monday, 10), a => a.Status = status);

        // The query and the index agree on which rows take a time
        (await InClinicAsync(clinic, c => c.Appointments.Where(Appointment.TakesTime).CountAsync())).ShouldBe(keeps ? 1 : 0);

        if (keeps)
        {
            await ShouldFailOnAsync(BookingIndexes.AppointmentSlot, () => AddRowAsync(clinic, At(Monday, 10)));
        }
        else
        {
            await AddRowAsync(clinic, At(Monday, 10));
        }
    }

    [Fact]
    public async Task Bookings_Without_A_Time_Should_Not_Clash_Nor_Should_Clinics()
    {
        var clinic = await CreateClinicAsync();
        var other = await CreateClinicAsync();

        await AddRowAsync(clinic, new Wish(Monday, null));
        await AddRowAsync(clinic, new Wish(Monday, null));
        await AddRowAsync(clinic, At(Monday, 10));
        await AddRowAsync(other, At(Monday, 10));
    }

    [Fact]
    public async Task A_Booking_Should_Not_Refer_To_Another_Clinics_Rows()
    {
        var mine = await CreateClinicAsync();
        var theirs = await CreateClinicAsync();
        await AddRowAsync(theirs, At(Monday, 10));
        var theirAppointment = await InClinicAsync(theirs, c => c.Appointments.Select(a => a.Id).SingleAsync());

        foreach (var change in new Action<Appointment>[]
                 {
                     a => a.BranchId = theirs.BranchId,
                     a => a.ServiceId = theirs.ServiceId,
                     a => a.ScheduleSessionId = theirs.SessionId,
                     a => a.DoctorId = theirs.DoctorId,
                     a => (a.Type, a.OriginalAppointmentId) = (AppointmentType.FollowUp, theirAppointment)
                 })
        {
            await ShouldFailOnAsync("FK_Appointments_", () => AddRowAsync(mine, At(Monday, 11), change));
        }

        await ShouldFailOnAsync("CK_Appointments_Original",
            () => AddRowAsync(mine, At(Monday, 11), a => a.Type = AppointmentType.FollowUp));

        await ShouldFailOnAsync("FK_AppointmentStatusHistory_Appointments", () => InClinicAsync(mine, context =>
        {
            context.Add(new AppointmentStatusHistory
            {
                TenantId = mine.TenantId, AppointmentId = theirAppointment, Action = AppointmentAction.Created,
                ActorType = AppointmentActor.System
            });
            return Task.FromResult(true);
        }));
    }

    [Fact]
    public async Task Status_Changes_Should_Be_Saved_With_Their_History_And_Guarded_By_The_Row_Version()
    {
        var clinic = await CreateClinicAsync();
        var wish = At(Monday, 10);
        using (ActFor(clinic))
        {
            await Transaction().RunAsync(clinic.DoctorId, wish.Dates, context => SaveAppointmentAsync(clinic, wish, context));
        }

        var stale = await InClinicAsync(clinic, c => c.Appointments.AsNoTracking().SingleAsync());

        await InClinicAsync(clinic, async context =>
        {
            await Resolve<AppointmentManager>().ChangeStatusAsync(
                await context.Appointments.SingleAsync(), AppointmentStatus.CancelledByDoctor, AppointmentActor.Staff, "ill");
            return true;
        });

        var history = await InClinicAsync(clinic, c => c.AppointmentStatusHistory.OrderBy(h => h.Id).ToListAsync());
        history.Select(h => (h.Action, h.FromStatus, h.ToStatus, h.ActorType, h.Reason)).ShouldBe(new[]
        {
            (AppointmentAction.Created, (AppointmentStatus?)null, AppointmentStatus.Confirmed, AppointmentActor.Patient, null),
            (AppointmentAction.StatusChanged, (AppointmentStatus?)AppointmentStatus.Confirmed, AppointmentStatus.CancelledByDoctor,
                AppointmentActor.Staff, "ill")
        });

        await Should.ThrowAsync<Exception>(() => InClinicAsync(clinic, context =>
        {
            stale.Status = AppointmentStatus.Completed;
            context.Update(stale);
            return Task.FromResult(true);
        }));
    }

    [Fact]
    public async Task A_Change_Of_The_Setup_Should_List_The_Future_Appointments_It_Touches()
    {
        var clinic = await CreateClinicAsync();
        var other = await CreateClinicAsync();
        var past = Monday.AddYears(-10);

        var ten = await AddRowAsync(clinic, At(Monday, 10));
        var noon = await AddRowAsync(clinic, At(Monday, 12));
        var untimed = await AddRowAsync(clinic, new Wish(Monday, null));
        var nextWeek = await AddRowAsync(clinic, At(Monday.AddDays(7), 10));
        await AddRowAsync(clinic, At(Monday, 13), a => a.Status = AppointmentStatus.CancelledByPatient);
        await AddRowAsync(clinic, At(past, 10));
        await AddRowAsync(clinic, new Wish(past, null));
        await AddRowAsync(other, At(Monday, 10));

        async Task ShouldList(AppointmentScope scope, params string[] expected)
        {
            var found = await InClinicAsync(clinic, _ => Resolve<AffectedAppointments>().GetAsync(scope));
            found.Select(a => a.Number).ShouldBe(expected, ignoreOrder: true);
        }

        // A session of yesterday may still be running past midnight, the day before is over
        var today = EgyptTime.Today(Clock.Now);
        var lastNight = await AddRowAsync(clinic, new Wish(today.AddDays(-1), null));
        await AddRowAsync(clinic, new Wish(today.AddDays(-2), null));

        var all = new[] { ten, noon, untimed, nextWeek, lastNight };
        await ShouldList(new AppointmentScope(), all);
        await ShouldList(new AppointmentScope(BranchId: clinic.BranchId), all);
        await ShouldList(new AppointmentScope(ServiceId: clinic.ServiceId), all);
        await ShouldList(new AppointmentScope(ScheduleSessionId: clinic.SessionId), all);
        await ShouldList(new AppointmentScope(BranchId: other.BranchId));
        await ShouldList(new AppointmentScope(ServiceId: other.ServiceId));
        await ShouldList(new AppointmentScope(ScheduleSessionId: other.SessionId));

        // Leave without times: the sessions that start on these dates
        await ShouldList(new AppointmentScope(Period: new ScheduleException { FromDate = Monday, ToDate = Monday }),
            ten, noon, untimed);

        // With times: what overlaps, and whatever has no time
        await ShouldList(new AppointmentScope(Period: new ScheduleException
        {
            FromDate = Monday, ToDate = Monday, StartTime = new TimeOnly(12, 15), EndTime = new TimeOnly(13, 0)
        }), noon, untimed);

        async Task ShouldBeWithoutDoctor(Clinic of, params string[] expected)
        {
            var found = await InClinicAsync(of, _ => Resolve<AffectedAppointments>().GetWithoutDoctorAsync());
            found.Select(a => a.Number).ShouldBe(expected, ignoreOrder: true);
        }

        Task LeaveAsync(Action<ScheduleException> set) => InClinicAsync(clinic, context =>
        {
            var leave = new ScheduleException
            {
                TenantId = clinic.TenantId, OwnerDoctorId = clinic.DoctorId, FromDate = Monday, ToDate = Monday
            };
            set(leave);
            context.Add(leave);
            return Task.FromResult(true);
        });

        // Saved ones, together. One that is over, or for another branch, takes nothing.
        await LeaveAsync(e => (e.FromDate, e.ToDate) = (past, past));
        await ShouldBeWithoutDoctor(clinic);
        await LeaveAsync(e => (e.StartTime, e.EndTime) = (new TimeOnly(12, 15), new TimeOnly(13, 0)));
        await ShouldBeWithoutDoctor(clinic, noon, untimed);
        await LeaveAsync(e => (e.FromDate, e.ToDate) = (Monday.AddDays(7), Monday.AddDays(8)));
        await ShouldBeWithoutDoctor(clinic, noon, untimed, nextWeek);
        await LeaveAsync(e => (e.FromDate, e.ToDate) = (today.AddDays(-1), today));
        await ShouldBeWithoutDoctor(clinic, noon, untimed, nextWeek, lastNight);
        await ShouldBeWithoutDoctor(other);
    }

    private static async Task ShouldFailOnAsync(string name, Func<Task> save)
    {
        var exception = await Should.ThrowAsync<Exception>(save);
        for (var e = exception; e != null; e = e.InnerException)
        {
            if (e is SqlException sql)
            {
                sql.Message.ShouldContain(name);
                return;
            }
        }

        throw exception;
    }
}
