using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Scheduling;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>
/// The managers refuse a time that overlaps another, with no other check around them. Each booking is 30 minutes.
/// </summary>
public class BookingOverlap_Tests : BookingSqlTestBase
{
    public BookingOverlap_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Time_Over_An_Appointment_Should_Be_Refused_And_A_Touching_One_Allowed(bool asHold)
    {
        var clinic = await CreateClinicAsync();
        await BookAsync(clinic, At(Monday, 10));

        await ShouldBeTakenAsync(clinic, At(Monday, 10, 15), asHold);
        await ShouldBeTakenAsync(clinic, At(Monday, 9, 45), asHold);
        await BookAsync(clinic, At(Monday, 10, 30), asHold);
        await BookAsync(clinic, At(Monday, 9, 30), asHold);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Live_Hold_Should_Take_Its_Time_And_An_Expired_One_Should_Not(bool asHold)
    {
        var clinic = await CreateClinicAsync();
        await BookAsync(clinic, At(Monday, 10), asHold: true);

        await ShouldBeTakenAsync(clinic, At(Monday, 10, 15), asHold);

        await InClinicAsync(clinic, async context =>
        {
            (await context.AppointmentHolds.SingleAsync()).ExpiresAt = Abp.Timing.Clock.Now.AddSeconds(-1);
            return true;
        });
        await BookAsync(clinic, At(Monday, 10, 15), asHold);
    }

    [Theory]
    [InlineData(AppointmentStatus.Completed, true)]
    [InlineData(AppointmentStatus.CancelledByPatient, false)]
    [InlineData(AppointmentStatus.ReschedulingPending, false)]
    public async Task Only_Appointments_That_Take_Their_Time_Should_Count(AppointmentStatus status, bool taken)
    {
        var clinic = await CreateClinicAsync();
        await AddRowAsync(clinic, At(Monday, 10), a => a.Status = status);

        if (taken)
        {
            await ShouldBeTakenAsync(clinic, At(Monday, 10, 15));
        }
        else
        {
            await BookAsync(clinic, At(Monday, 10, 15));
        }
    }

    [Fact]
    public async Task Every_Branch_Of_The_Doctor_Should_Count_And_No_Other_Clinic()
    {
        var clinic = await CreateClinicAsync();
        var elsewhere = await AddBranchAsync(clinic);
        var other = await CreateClinicAsync();
        await BookAsync(clinic, At(Monday, 10));

        await ShouldBeTakenAsync(elsewhere, At(Monday, 10, 15));
        await ShouldBeTakenAsync(elsewhere, At(Monday, 10, 15), asHold: true);
        await BookAsync(other, At(Monday, 10, 15));
    }

    [Fact]
    public async Task The_Buffers_Of_Both_Bookings_Should_Count()
    {
        var clinic = await CreateClinicAsync();
        await AddRowAsync(clinic, At(Monday, 10), a => a.BlockedUntilUtc = a.EndUtc.Value.AddMinutes(15));

        await ShouldBeTakenAsync(clinic, At(Monday, 10, 30));
        await BookAsync(clinic, At(Monday, 10, 45));

        // The buffer of the new one would run into the appointment at 10:00
        var before = At(Monday, 9, 30);
        await Should.ThrowAsync<BookingRefusedException>(() => RunAsync(clinic, before, context =>
        {
            var appointment = NewAppointment(clinic, before);
            appointment.BlockedUntilUtc = appointment.EndUtc.Value.AddMinutes(15);
            return Resolve<AppointmentManager>().CreateAsync(context, appointment, AppointmentActor.Staff);
        }));
    }

    [Fact]
    public async Task Bookings_Around_Midnight_And_The_Longest_Ones_Should_Count()
    {
        var clinic = await CreateClinicAsync();
        await BookAsync(clinic, At(Monday, 23, 45));

        await ShouldBeTakenAsync(clinic, At(Tuesday, 0, 0));
        await BookAsync(clinic, At(Tuesday, 0, 15));

        // Eight hours with two hours of buffer, started almost ten hours before
        await AddRowAsync(clinic, At(Tuesday, 8), a =>
        {
            a.EndUtc = a.StartUtc.Value.AddMinutes(480);
            a.BlockedUntilUtc = a.StartUtc.Value.AddMinutes(600);
        });
        await ShouldBeTakenAsync(clinic, At(Tuesday, 17, 45));
        await BookAsync(clinic, At(Tuesday, 18));
    }

    [Fact]
    public async Task A_Hold_Should_Become_An_Appointment_Over_Its_Own_Time_Only()
    {
        var clinic = await CreateClinicAsync();
        var wish = At(Monday, 10);
        await BookAsync(clinic, wish, asHold: true);
        var holdId = await InClinicAsync(clinic, c => c.AppointmentHolds.Select(h => h.Id).SingleAsync());
        Task ConvertAsync() => RunAsync(clinic, wish, async context =>
        {
            (await Resolve<AppointmentHoldManager>().TryConvertAsync(
                context, holdId, NewAppointment(clinic, wish), AppointmentActor.Patient)).ShouldBeTrue();
        });

        // Somebody else's appointment over the same time, which only a raw row can be
        await AddRowAsync(clinic, At(Monday, 10, 15));
        (await Should.ThrowAsync<BookingRefusedException>(ConvertAsync)).Refusal.ShouldBe(BookingRefusal.SlotTaken);

        await InClinicAsync(clinic, async context =>
        {
            context.RemoveRange(await context.Appointments.ToListAsync());
            return true;
        });
        await ConvertAsync();
    }

    [Fact]
    public async Task A_Rescheduled_Appointment_Should_Not_Be_Confirmed_Over_Another()
    {
        var clinic = await CreateClinicAsync();
        var wish = At(Monday, 10);
        await AddRowAsync(clinic, wish, a => a.Status = AppointmentStatus.ReschedulingPending);
        var id = await InClinicAsync(clinic, c => c.Appointments.Select(a => a.Id).SingleAsync());
        await BookAsync(clinic, At(Monday, 10, 15));

        var exception = await Should.ThrowAsync<BookingRefusedException>(() => RunAsync(clinic, wish,
            context => Resolve<AppointmentManager>().ConfirmRescheduledAsync(context, id, AppointmentActor.Staff)));

        exception.Refusal.ShouldBe(BookingRefusal.SlotTaken);
    }

    [Fact]
    public async Task A_Row_That_Was_Saved_Before_Should_Be_Refused()
    {
        var clinic = await CreateClinicAsync();
        var wish = At(Monday, 10);
        var appointment = NewAppointment(clinic, wish);
        appointment.Id = 5;

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => RunAsync(clinic, wish,
            context => Resolve<AppointmentManager>().CreateAsync(context, appointment, AppointmentActor.Staff)));

        exception.Message.ShouldContain("inside the work");
    }

    private Task BookAsync(Clinic clinic, Wish wish, bool asHold = false)
    {
        return RunAsync(clinic, wish, context => SaveAsync(clinic, wish, context, asHold));
    }

    private async Task ShouldBeTakenAsync(Clinic clinic, Wish wish, bool asHold = false)
    {
        var exception = await Should.ThrowAsync<BookingRefusedException>(() => BookAsync(clinic, wish, asHold));
        exception.Refusal.ShouldBe(BookingRefusal.SlotTaken);
    }

    private async Task RunAsync(Clinic clinic, Wish lockFor, Func<BookingContext, Task> work)
    {
        using var session = ActFor(clinic);
        await Transaction().RunAsync(clinic.DoctorId, lockFor.Dates, async context =>
        {
            await work(context);
            return true;
        });
    }

    /// <summary>The same doctor in another branch, with a session there.</summary>
    private Task<Clinic> AddBranchAsync(Clinic clinic)
    {
        return InClinicAsync(clinic, async context =>
        {
            var first = await context.Branches.AsNoTracking().SingleAsync();
            var branch = new Branch
            {
                TenantId = clinic.TenantId, OwnerDoctorId = clinic.DoctorId, Name = "Other", Address = "Street",
                GeoUnitId = first.GeoUnitId
            };
            context.Add(branch);
            await context.SaveChangesAsync();

            var session = new ScheduleSession
            {
                TenantId = clinic.TenantId, OwnerDoctorId = clinic.DoctorId, BranchId = branch.Id,
                DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(15, 0), EndTime = new TimeOnly(18, 0),
                SlotMinutes = 15, ValidFrom = new DateOnly(2026, 1, 1)
            };
            context.Add(session);
            await context.SaveChangesAsync();

            return clinic with { BranchId = branch.Id, SessionId = session.Id };
        });
    }
}
