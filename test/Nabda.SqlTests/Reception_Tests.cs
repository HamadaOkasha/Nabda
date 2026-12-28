using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Data;
using Nabda.Patients;
using Nabda.Queue;
using Nabda.Scheduling;
using Nabda.Services;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>What the reception does with an appointment, and the queue on the day.</summary>
public class Reception_Tests : OpenClinicSqlTestBase, IDisposable
{
    private readonly IClockProvider _originalClock = Clock.Provider;

    private TestClock Time { get; } = new();

    public Reception_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        Clock.Provider = Time;
    }

    public void Dispose()
    {
        Clock.Provider = _originalClock;
    }

    private QueueManager Queue => Resolve<QueueManager>();

    [Fact]
    public async Task The_Clinic_Should_Approve_Move_And_Cancel()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        await ConfirmAsync(await HoldAsync(clinic, 10));
        var id = await OnlyIdAsync(clinic);

        await Bookings.ConfirmByClinicAsync(id);
        await Bookings.ConfirmByClinicAsync(id);
        var key = Guid.NewGuid();
        await MoveAsync(id, Choice(clinic, 11), key);
        await MoveAsync(id, Choice(clinic, 11), key);
        await Should.ThrowAsync<UserFriendlyException>(() => MoveAsync(id, Choice(clinic, 11)));
        // More often than a patient may, and after their deadline
        await InClinicAsync(clinic, async context =>
            (await context.Appointments.SingleAsync()).CancellationDeadlineHours = 1_000_000);
        await MoveAsync(id, Choice(clinic, 12));
        await BookByClinicAsync(Choice(clinic, 13));
        await RefusedAsync(BookingRefusal.SlotTaken, () => MoveAsync(id, Choice(clinic, 13)));

        await Bookings.CancelByClinicAsync(id, false, "The doctor travels");
        await Bookings.CancelByClinicAsync(id, true, "Again");
        await Should.ThrowAsync<UserFriendlyException>(() => MoveAsync(id, Choice(clinic, 10)));
        await Should.ThrowAsync<UserFriendlyException>(() => Bookings.ConfirmByClinicAsync(id));

        var appointment = await AppointmentAsync(clinic, id);
        appointment.Status.ShouldBe(AppointmentStatus.CancelledByDoctor);
        appointment.RescheduleCount.ShouldBe(2);
        var last = await InClinicAsync(clinic, context => context.AppointmentStatusHistory.AsNoTracking()
            .Where(h => h.AppointmentId == id).OrderBy(h => h.Id).LastAsync());
        (last.ActorType, last.Reason).ShouldBe((AppointmentActor.Staff, "The doctor travels"));
        (await MessagesAsync(clinic, id)).ShouldBe(new[]
        {
            PatientMessage.Received, PatientMessage.Confirmed, PatientMessage.Rescheduled, PatientMessage.Rescheduled,
            PatientMessage.CancelledByClinic
        });
    }

    [Fact]
    public async Task An_Appointment_That_Lost_Its_Time_Should_Be_Confirmed_With_A_New_One()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var id = await BookAsync(clinic, 10);
        await InClinicAsync(clinic, async context =>
            (await context.Appointments.SingleAsync()).Status = AppointmentStatus.ReschedulingPending);

        await MoveAsync(id, Choice(clinic, 12));

        (await AppointmentAsync(clinic, id)).Status.ShouldBe(AppointmentStatus.Confirmed);
        var move = await InClinicAsync(clinic, context => context.AppointmentStatusHistory.AsNoTracking()
            .SingleAsync(h => h.Action == AppointmentAction.Rescheduled));
        (move.FromStatus, move.ToStatus).ShouldBe((AppointmentStatus.ReschedulingPending, AppointmentStatus.Confirmed));
    }

    [Fact]
    public async Task Another_Clinic_Should_Not_Reach_An_Appointment_Or_The_Queue()
    {
        var clinic = await CreateOpenClinicAsync();
        var other = await CreateOpenClinicAsync();
        long id, entry;
        using (ActFor(clinic))
        {
            id = await BookAsync(clinic, 10);
            SetTime(9, 50);
            entry = await Queue.CheckInAsync(clinic.DoctorId, id);
        }

        using var session = ActFor(other);
        foreach (var attempt in new Func<Task>[]
                 {
                     () => Bookings.ConfirmByClinicAsync(id),
                     () => Bookings.CancelByClinicAsync(id, false, "x"),
                     () => MoveAsync(id, Choice(other, 11)),
                     () => Queue.CheckInAsync(other.DoctorId, id),
                     () => Queue.StartAsync(other.DoctorId, entry),
                     () => Queue.LeaveAsync(other.DoctorId, entry),
                     () => Queue.CallNextAsync(clinic.DoctorId, clinic.SessionId, Monday)
                 })
        {
            await Should.ThrowAsync<Abp.Domain.Entities.EntityNotFoundException>(attempt);
        }

        (await Queue.CallNextAsync(other.DoctorId, clinic.SessionId, Monday)).ShouldBeNull();
        (await InUnitOfWorkAsync(async () => await (await Resolve<ClinicPatients>().GetAllAsync()).CountAsync())).ShouldBe(1);
        (await EntryAsync(clinic, entry)).Status.ShouldBe(QueueStatus.Waiting);
    }

    [Fact]
    public async Task A_Visit_Should_Go_Through_The_Queue_And_Complete_The_Appointment()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var doctor = clinic.DoctorId;
        var ten = await BookAsync(clinic, 10);
        var eleven = await BookAsync(clinic, 11);
        await ConfirmAsync(await HoldAsync(clinic, 12));
        var pending = await InClinicAsync(clinic, context => context.Appointments
            .Where(a => a.Status == AppointmentStatus.Pending).Select(a => a.Id).SingleAsync());

        await ThrowsAsync(() => Queue.CheckInAsync(doctor, ten)); // Not today
        SetTime(9, 55);
        await ThrowsAsync(() => Queue.CheckInAsync(doctor, pending));
        var second = await Queue.CheckInAsync(doctor, eleven);
        var first = await Queue.CheckInAsync(doctor, ten);
        (await Queue.CheckInAsync(doctor, ten)).ShouldBe(first);
        (await EntryAsync(clinic, second)).QueueNumber.ShouldBe(1);
        (await EntryAsync(clinic, first)).QueueNumber.ShouldBe(2);

        // Who is here cannot be cancelled or moved
        await ThrowsAsync(() => Bookings.CancelByClinicAsync(ten, false, "x"));
        await ThrowsAsync(() => MoveAsync(ten, Choice(clinic, 13)));
        await InClinicAsync(clinic, async context =>
            (await context.Appointments.SingleAsync(a => a.Id == eleven)).CancellationDeadlineHours = 0);
        await RefusedAsync(BookingRefusal.ChangeNotAllowed, () => Bookings.CancelByPatientAsync(eleven));

        SetTime(10, 0);
        (await Queue.CallNextAsync(doctor, clinic.SessionId, Monday)).ShouldBe(first);
        await ThrowsAsync(() => Queue.CallNextAsync(doctor, clinic.SessionId, Monday));
        await ThrowsAsync(() => Queue.FinishAsync(doctor, first));
        await Queue.StartAsync(doctor, first);
        await Queue.StartAsync(doctor, first);
        await ThrowsAsync(() => Queue.StartAsync(doctor, second));
        await ThrowsAsync(() => Queue.LeaveAsync(doctor, first));
        await Queue.FinishAsync(doctor, first);
        await Queue.FinishAsync(doctor, first);

        (await AppointmentAsync(clinic, ten)).Status.ShouldBe(AppointmentStatus.Completed);
        var entry = await EntryAsync(clinic, first);
        entry.Status.ShouldBe(QueueStatus.Completed);
        new[] { entry.CalledTime, entry.StartTime, entry.EndTime }.ShouldAllBe(t => t != null);
        await ThrowsAsync(() => Queue.ReturnToWaitingAsync(doctor, first));

        // The wrong patient was started
        await Queue.StartAsync(doctor, second);
        await Queue.ReturnToWaitingAsync(doctor, second);
        (await EntryAsync(clinic, second)).StartTime.ShouldBeNull();

        // Does not answer twice
        for (var i = 0; i < 2; i++)
        {
            (await Queue.CallNextAsync(doctor, clinic.SessionId, Monday)).ShouldBe(second);
            await Queue.SkipAsync(doctor, second);
            await Queue.SkipAsync(doctor, second);
        }

        (await EntryAsync(clinic, second)).Status.ShouldBe(QueueStatus.Left);
        (await Queue.CallNextAsync(doctor, clinic.SessionId, Monday)).ShouldBeNull();
        (await InClinicAsync(clinic, context => context.QueueStatusHistories.AsNoTracking()
                .Where(h => h.QueueEntryId == second).OrderBy(h => h.Id).Select(h => h.ToStatus).ToListAsync()))
            .ShouldBe(new[]
            {
                QueueStatus.Waiting, QueueStatus.InConsultation, QueueStatus.Waiting, QueueStatus.Called, QueueStatus.Skipped,
                QueueStatus.Called, QueueStatus.Left
            });

        // They come back after all, with their number
        (await Queue.CheckInAsync(doctor, eleven)).ShouldBe(second);
        entry = await EntryAsync(clinic, second);
        (entry.Status, entry.QueueNumber, entry.SkipCount).ShouldBe((QueueStatus.Waiting, 1, 0));
    }

    [Fact]
    public async Task Closing_A_Session_Should_Say_Who_Did_Not_Come()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var doctor = clinic.DoctorId;
        var missed = await BookAsync(clinic, 10);
        var left = await BookAsync(clinic, 11);
        await ConfirmAsync(await HoldAsync(clinic, 12));
        var later = await BookAsync(clinic, 13);

        SetTime(11, 0);
        var entry = await Queue.CheckInAsync(doctor, left);
        await ThrowsAsync(CloseAsync); // Someone waits
        await Queue.LeaveAsync(doctor, entry);
        await ThrowsAsync(CloseAsync); // One is still to come
        (await AppointmentAsync(clinic, missed)).Status.ShouldBe(AppointmentStatus.Confirmed);

        await Bookings.CancelByClinicAsync(later, true, "Called");
        SetTime(12, 16);
        (await CloseAsync()).ShouldBe(new ClosedSession(1, 1, 1));
        (await CloseAsync()).ShouldBe(new ClosedSession(0, 0, 0));
        (await AppointmentAsync(clinic, missed)).Status.ShouldBe(AppointmentStatus.NoShow);
        (await AppointmentAsync(clinic, left)).Status.ShouldBe(AppointmentStatus.CancelledByPatient);

        // They came after all, on the same day only
        SetTime(13, 0);
        await Queue.CheckInAsync(doctor, missed);
        (await AppointmentAsync(clinic, missed)).Status.ShouldBe(AppointmentStatus.Confirmed);

        Task<ClosedSession> CloseAsync() => Queue.CloseSessionAsync(doctor, clinic.SessionId, Monday);
    }

    [Fact]
    public async Task Requests_At_Once_Should_Number_Call_And_Start_One_By_One()
    {
        var clinic = await CreateOpenClinicAsync((service, _) => service.DurationMinutes = 15);
        var ids = new List<long>();
        using (ActFor(clinic))
        {
            for (var hour = 10; hour < 14; hour++)
            {
                ids.Add(await BookAsync(clinic, hour));
            }

            SetTime(9, 55);
        }

        // Each patient twice
        var arrivals = ids.Concat(ids).Select(id => RunAsync(() => Queue.CheckInAsync(clinic.DoctorId, id)));
        var entries = (await Task.WhenAll(arrivals)).Distinct().ToList();
        entries.Count.ShouldBe(4);
        (await InClinicAsync(clinic, context => context.QueueEntries.Select(e => e.QueueNumber).OrderBy(n => n).ToListAsync()))
            .ShouldBe(new[] { 1, 2, 3, 4 });

        var called = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => TryAsync(
            () => Queue.CallNextAsync(clinic.DoctorId, clinic.SessionId, Monday))));
        called.Count(c => c).ShouldBe(1);
        var started = await Task.WhenAll(entries.Select(e => TryAsync(() => Queue.StartAsync(clinic.DoctorId, e))));
        started.Count(s => s).ShouldBe(1);
        (await InClinicAsync(clinic, context => context.QueueEntries
            .CountAsync(e => e.Status == QueueStatus.InConsultation))).ShouldBe(1);

        async Task<T> RunAsync<T>(Func<Task<T>> work)
        {
            await Task.Yield();
            using var session = ActFor(clinic);
            return await work();
        }

        async Task<bool> TryAsync(Func<Task> work)
        {
            try
            {
                return await RunAsync(async () =>
                {
                    await work();
                    return true;
                });
            }
            catch (UserFriendlyException)
            {
                return false;
            }
        }
    }

    private void SetTime(int hour, int minute)
    {
        Time.Offset = At(Monday, hour, minute).StartUtc.Value.AddSeconds(1) - DateTime.UtcNow;
    }

    private static async Task ThrowsAsync(Func<Task> work)
    {
        await Should.ThrowAsync<UserFriendlyException>(work);
    }

    private Task MoveAsync(long id, SlotChoice to, Guid? key = null)
    {
        return Bookings.RescheduleByClinicAsync(
            key ?? Guid.NewGuid(), id, to.BranchId, to.ScheduleSessionId, to.SessionDate, to.StartUtc);
    }

    private async Task<long> BookAsync(Clinic clinic, int hour)
    {
        var number = await BookByClinicAsync(Choice(clinic, hour));

        return await InClinicAsync(clinic,
            context => context.Appointments.Where(a => a.Number == number).Select(a => a.Id).SingleAsync());
    }

    private Task<long> OnlyIdAsync(Clinic clinic)
    {
        return InClinicAsync(clinic, context => context.Appointments.Select(a => a.Id).SingleAsync());
    }

    private Task<Appointment> AppointmentAsync(Clinic clinic, long id)
    {
        return InClinicAsync(clinic, context => context.Appointments.AsNoTracking().SingleAsync(a => a.Id == id));
    }

    private Task<QueueEntry> EntryAsync(Clinic clinic, long id)
    {
        return InClinicAsync(clinic, context => context.QueueEntries.AsNoTracking().SingleAsync(e => e.Id == id));
    }

    private Task<PatientMessage[]> MessagesAsync(Clinic clinic, long appointmentId)
    {
        return InClinicAsync(clinic, async context => (await context.OutboxMessages.AsNoTracking()
                .Where(m => m.TenantId == clinic.TenantId && m.EventType == PatientNotification.Type)
                .OrderBy(m => m.Id).Select(m => m.PayloadJson).ToListAsync())
            .Select(p => JsonSerializer.Deserialize<PatientNotification.Payload>(p))
            .Where(p => p.AppointmentId == appointmentId).Select(p => p.Message).ToArray());
    }
}
