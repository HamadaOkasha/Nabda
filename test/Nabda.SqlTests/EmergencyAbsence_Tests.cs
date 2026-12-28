using Abp.Domain.Entities;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Absences;
using Nabda.Bookings;
using Nabda.Queue;
using Nabda.Scheduling;
using Nabda.Timing;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>The doctor cannot be there: no booking is lost, and none is changed silently.</summary>
public class EmergencyAbsence_Tests : OpenClinicSqlTestBase, IDisposable
{
    private static readonly DateOnly NextMonday = Monday.AddDays(7);

    private readonly IClockProvider _originalClock = Clock.Provider;

    private TestClock Time { get; } = new();

    private EmergencyAbsenceManager Absences => Resolve<EmergencyAbsenceManager>();

    public EmergencyAbsence_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        Clock.Provider = Time;
    }

    public void Dispose()
    {
        Clock.Provider = _originalClock;
    }

    [Fact]
    public async Task It_Is_Counted_First_And_Then_Takes_The_Times_And_Tells_The_Patients()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var before = await BookedAsync(clinic, 10);
        var pending = await BookedAsync(clinic, 12, AppointmentStatus.Pending);
        await BookedAsync(clinic, 13);
        // From 12:05, which is in the middle of a visit
        var details = Day(At(Monday, 12, 5).StartUtc, At(Monday, 13, 0).StartUtc);

        var counted = await Absences.CreateAsync(clinic.DoctorId, details, 0);
        (counted.EventId, counted.AppointmentCount).ShouldBe((null, 1));
        (await StatusAsync(clinic, pending)).ShouldBe(AppointmentStatus.Pending);

        var saved = await Absences.CreateAsync(clinic.DoctorId, details, 1);
        (await Absences.CreateAsync(clinic.DoctorId, details, 1)).EventId.ShouldBe(saved.EventId); // Pressed twice
        (await StatusAsync(clinic, pending)).ShouldBe(AppointmentStatus.ReschedulingPending);
        (await StatusAsync(clinic, before)).ShouldBe(AppointmentStatus.Confirmed);
        (await RowAsync(clinic, pending)).ResumeStatus.ShouldBe(AppointmentStatus.Pending);
        (await MessagesAsync(clinic, pending, PatientMessage.DoctorAway)).ShouldBe(1);

        await RefusedAsync(BookingRefusal.NotAvailable, () => HoldAsync(clinic, 12, 30));
        await RefusedAsync(BookingRefusal.NotAvailable, () => BookByClinicAsync(Choice(clinic, 12, 30)));
        await BookByClinicAsync(Choice(clinic, 13, 30));

        // It has no time, so nothing of an ordinary booking can be done with it
        await RefusedAsync(BookingRefusal.ChangeNotAllowed, () => Bookings.CancelByPatientAsync(pending));
        await RefusedAsync(BookingRefusal.ChangeNotAllowed, () => Bookings.RescheduleByPatientAsync(
            Guid.NewGuid(), pending, clinic.SessionId, NextMonday, At(NextMonday, 10).StartUtc));
        await Should.ThrowAsync<UserFriendlyException>(() => Bookings.ConfirmByClinicAsync(pending));
    }

    [Fact]
    public async Task Bookings_At_The_Same_Moment_Are_Refused_Or_Told()
    {
        for (var round = 0; round < 3; round++)
        {
            var clinic = await CreateOpenClinicAsync();
            var turn = -1;
            await AllAtOnceAsync(clinic, 9, async () =>
            {
                var i = System.Threading.Interlocked.Increment(ref turn);
                if (i != 4)
                {
                    await BookByClinicAsync(Choice(clinic, 10 + i / 4, i % 4 * 15));
                    return;
                }

                var result = await Absences.CreateAsync(clinic.DoctorId, WholeMonday, 0);
                while (result.EventId == null)
                {
                    result = await Absences.CreateAsync(clinic.DoctorId, WholeMonday, result.AppointmentCount);
                }
            });

            using var session = ActFor(clinic);
            var booked = await InClinicAsync(clinic, c => c.Appointments.CountAsync());
            (await InClinicAsync(clinic, c => c.Appointments.CountAsync(a =>
                a.Status == AppointmentStatus.ReschedulingPending &&
                c.EmergencyClosureAppointments.Any(r => r.AppointmentId == a.Id && r.Outcome == null)))).ShouldBe(booked);
        }
    }

    [Fact]
    public async Task Patients_Choose_Without_The_Limits_Of_A_Move_And_One_Time_Goes_To_One_Of_Them()
    {
        var clinic = await CreateOpenClinicAsync((_, settings) =>
        {
            settings.CancellationDeadlineHours = 48;
            settings.BookingPaused = true;
        });
        using var session = ActFor(clinic);
        var first = await BookedAsync(clinic, 10);
        var second = await BookedAsync(clinic, 11, AppointmentStatus.Pending);
        SetTime(Monday, 9, 0);
        await SaveAsync(clinic, WholeMonday);

        var turn = -1;
        var results = await AllAtOnceAsync(clinic, 2, () => ChooseAsync(
            clinic, System.Threading.Interlocked.Increment(ref turn) == 0 ? first : second, 10));
        results.Count(r => r == null).ShouldBe(1);
        results.ShouldContain(BookingRefusal.SlotTaken);

        var (winner, loser) = await StatusAsync(clinic, first) != AppointmentStatus.ReschedulingPending ? (first, second) : (second, first);
        var key = Guid.NewGuid();
        await ChooseAsync(clinic, loser, 11, key);
        await ChooseAsync(clinic, loser, 11, key); // Pressed twice
        await RefusedAsync(BookingRefusal.ChangeNotAllowed, () => ChooseAsync(clinic, loser, 12));

        // Each has what it had: its status, its price and the one move of the patient
        (await StatusAsync(clinic, first)).ShouldBe(AppointmentStatus.Confirmed);
        (await StatusAsync(clinic, second)).ShouldBe(AppointmentStatus.Pending);
        var moved = await AppointmentAsync(clinic, winner);
        (moved.RescheduleCount, moved.LocalDate).ShouldBe((0, NextMonday));
        var row = await RowAsync(clinic, winner);
        (row.Outcome, row.DecidedBy, row.NewDate, row.OldDate)
            .ShouldBe((AbsenceOutcome.Moved, AppointmentActor.Patient, NextMonday, Monday));
        (await MessagesAsync(clinic, winner, PatientMessage.Rescheduled)).ShouldBe(1);
    }

    [Fact]
    public async Task Who_Declines_Gets_Everything_Back_Also_After_The_Deadline()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var byPatient = await BookedAsync(clinic, 10);
        var byPhone = await BookedAsync(clinic, 11);
        var byClinic = await BookedAsync(clinic, 12);
        await InClinicAsync(clinic, async c =>
        {
            foreach (var appointment in await c.Appointments.ToListAsync())
            {
                (appointment.KeepDeposit, appointment.PaymentStatus) = (true, AppointmentPaymentStatus.PartiallyPaid);
            }

            return true;
        });
        SetTime(Monday, 9, 30);
        await SaveAsync(clinic, WholeMonday);

        await Bookings.DeclineAfterAbsenceAsync(byPatient);
        await Bookings.DeclineAfterAbsenceAsync(byPatient);
        await Bookings.CancelByClinicAsync(byPhone, true, "Asked");
        SetTime(Monday, 13, 0); // Also when its old time has passed, the patient is told
        await Bookings.CancelByClinicAsync(byClinic, false, "No answer");

        (await InClinicAsync(clinic, c => c.Appointments.Where(Appointment.OwesRefund).CountAsync())).ShouldBe(3);
        (await RowAsync(clinic, byPatient)).Outcome.ShouldBe(AbsenceOutcome.RefundAsked);
        (await RowAsync(clinic, byPhone)).Outcome.ShouldBe(AbsenceOutcome.RefundAsked);
        (await RowAsync(clinic, byClinic)).Outcome.ShouldBe(AbsenceOutcome.CancelledByClinic);
        (await MessagesAsync(clinic, byClinic, PatientMessage.CancelledByClinic)).ShouldBe(1);
        await RefusedAsync(BookingRefusal.ChangeNotAllowed, () => ChooseAsync(clinic, byPatient, 10));
    }

    [Fact]
    public async Task Who_Waits_Is_Sent_Home_But_Not_Who_Is_With_The_Doctor()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var inside = await BookedAsync(clinic, 10);
        var waiting = await BookedAsync(clinic, 11);
        SetTime(Monday, 10, 0);
        var walkIn = await IdAsync(clinic, await BookByClinicAsync(
            new SlotChoice(clinic.DoctorId, clinic.BranchId, clinic.ServiceId, clinic.SessionId, Monday, null), true));
        var queue = Resolve<QueueManager>();
        var entry = await queue.CheckInAsync(clinic.DoctorId, inside);
        await queue.StartAsync(clinic.DoctorId, entry);
        await queue.CheckInAsync(clinic.DoctorId, waiting);
        await queue.CheckInAsync(clinic.DoctorId, walkIn);
        SetTime(Monday, 12, 0); // Their time has passed

        var details = Day(null, At(Monday, 23, 0).StartUtc);
        var counted = await Absences.CreateAsync(clinic.DoctorId, details, 0);
        (counted.AppointmentCount, counted.PresentCount).ShouldBe((2, 2));
        await Absences.CreateAsync(clinic.DoctorId, details, 2);
        await queue.FinishAsync(clinic.DoctorId, entry);

        (await StatusAsync(clinic, inside)).ShouldBe(AppointmentStatus.Completed);
        (await InClinicAsync(clinic, c => c.QueueEntries.CountAsync(e => e.Status == QueueStatus.Left))).ShouldBe(2);
        // Closing the session must not count them as missed
        SetTime(Monday, 14, 30);
        await queue.CloseSessionAsync(clinic.DoctorId, clinic.SessionId, Monday);
        (await StatusAsync(clinic, waiting)).ShouldBe(AppointmentStatus.ReschedulingPending);
        await ChooseAsync(clinic, walkIn, 10);
        (await AppointmentAsync(clinic, walkIn)).IsWalkIn.ShouldBeFalse();
    }

    [Fact]
    public async Task Coming_Back_Earlier_Gives_The_Times_Back_That_Are_Free_And_To_Come()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var early = await BookedAsync(clinic, 10);
        var late = await BookedAsync(clinic, 13, AppointmentStatus.Pending);
        var next = At(Monday, 23, 0).StartUtc.Value;
        await SaveAsync(clinic, WholeMonday);
        SetTime(Monday, 9, 0);
        await Should.ThrowAsync<UserFriendlyException>(async () => await Absences.EndAsync(clinic.DoctorId, await EventAsync(clinic), next.AddDays(3)));

        (await Absences.EndAsync(clinic.DoctorId, await EventAsync(clinic), At(Monday, 12, 0).StartUtc)).ShouldBe(1);
        (await StatusAsync(clinic, late)).ShouldBe(AppointmentStatus.Pending);
        (await RowAsync(clinic, late)).Outcome.ShouldBe(AbsenceOutcome.Restored);
        (await MessagesAsync(clinic, late, PatientMessage.Received)).ShouldBe(1);
        (await StatusAsync(clinic, early)).ShouldBe(AppointmentStatus.ReschedulingPending);

        SetTime(Monday, 9, 30);
        (await Absences.EndAsync(clinic.DoctorId, await EventAsync(clinic), null)).ShouldBe(1);
        (await Absences.EndAsync(clinic.DoctorId, await EventAsync(clinic), null)).ShouldBe(0);
        (await StatusAsync(clinic, early)).ShouldBe(AppointmentStatus.Confirmed);
        (await MessagesAsync(clinic, early, PatientMessage.Confirmed)).ShouldBe(2); // With the one from the booking
        await BookByClinicAsync(Choice(clinic, 11));
    }

    [Fact]
    public async Task Another_Absence_Keeps_What_The_First_One_Gives_Back()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var id = await BookedAsync(clinic, 10);
        await SaveAsync(clinic, WholeMonday);
        var first = await EventAsync(clinic);
        await SaveAsync(clinic, Day(At(Monday, 8).StartUtc, At(Monday, 11).StartUtc));
        await InClinicAsync(clinic, c => c.Appointments.ExecuteUpdateAsync(s => s.SetProperty(a => a.ContactedAt, Monday.ToDateTime(default))));

        (await Absences.EndAsync(clinic.DoctorId, first, null)).ShouldBe(0);
        (await StatusAsync(clinic, id)).ShouldBe(AppointmentStatus.ReschedulingPending);
        await RefusedAsync(BookingRefusal.NotAvailable, () => BookByClinicAsync(Choice(clinic, 10, 30)));
        await BookByClinicAsync(Choice(clinic, 11));

        // Only the second one still stood in the way
        var second = await InClinicAsync(clinic, c => c.EmergencyClosureEvents.Where(e => e.Id != first).Select(e => e.Id).SingleAsync());
        (await Absences.EndAsync(clinic.DoctorId, second, null)).ShouldBe(1);
        var restored = await AppointmentAsync(clinic, id);
        (restored.Status, restored.ContactedAt).ShouldBe((AppointmentStatus.Confirmed, null));
    }

    [Fact]
    public async Task A_Time_That_Someone_Else_Reaches_Into_Is_Not_Given_Back_And_The_Absence_Still_Ends()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var id = await BookedAsync(clinic, 10);
        await SaveAsync(clinic, Day(At(Monday, 8).StartUtc, At(Monday, 10, 10).StartUtc));
        // The visit was longer when it was booked than the service is now
        await InClinicAsync(clinic, c => c.Appointments.ExecuteUpdateAsync(s => s
            .SetProperty(a => a.EndUtc, At(Monday, 10, 45).StartUtc).SetProperty(a => a.BlockedUntilUtc, At(Monday, 10, 45).StartUtc)));
        await BookByClinicAsync(Choice(clinic, 10, 30));

        (await Absences.EndAsync(clinic.DoctorId, await EventAsync(clinic), null)).ShouldBe(0);
        (await StatusAsync(clinic, id)).ShouldBe(AppointmentStatus.ReschedulingPending);
    }

    [Fact]
    public async Task No_One_Walks_In_While_The_Doctor_Is_Away()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var walkIn = new SlotChoice(clinic.DoctorId, clinic.BranchId, clinic.ServiceId, clinic.SessionId, Monday, null);
        SetTime(Monday, 11, 0);
        await SaveAsync(clinic, Day(null, At(Monday, 12).StartUtc));

        SetTime(Monday, 11, 30);
        await RefusedAsync(BookingRefusal.NotAvailable, () => BookByClinicAsync(walkIn, true));
        SetTime(Monday, 12, 0);
        await BookByClinicAsync(walkIn, true);
    }

    [Fact]
    public async Task Absences_One_After_Another_Leave_Times_To_Choose()
    {
        var clinic = await CreateOpenClinicAsync((_, settings) => settings.MaxDaysAhead = 10);
        using var session = ActFor(clinic);
        SetTime(Monday, 8, 0);
        var id = await BookedAsync(clinic, 10);
        await SaveAsync(clinic, Day(null, At(Monday.AddDays(30), 0).StartUtc));
        await SaveAsync(clinic, Day(At(Monday.AddDays(31), 0).StartUtc, At(Monday.AddDays(60), 0).StartUtc));

        var day = Monday.AddDays(63);
        await Bookings.ChooseAfterAbsenceAsync(
            Guid.NewGuid(), id, clinic.BranchId, clinic.SessionId, day, At(day, 10).StartUtc);
        (await StatusAsync(clinic, id)).ShouldBe(AppointmentStatus.Confirmed);
    }

    [Fact]
    public async Task A_Long_Absence_Still_Leaves_Times_To_Choose()
    {
        var clinic = await CreateOpenClinicAsync((_, settings) => settings.MaxDaysAhead = 10);
        using var session = ActFor(clinic);
        SetTime(Monday, 8, 0);
        var id = await BookedAsync(clinic, 10);
        await SaveAsync(clinic, Day(null, At(Monday.AddDays(30), 0).StartUtc));

        var day = Monday.AddDays(35);
        await RefusedAsync(BookingRefusal.NotAvailable, () => Bookings.BookByClinicAsync(
            Guid.NewGuid(), On(clinic, day, 10), false, NewPhone(), Mona, Nabda.Patients.ConsentChannel.Paper));
        await Bookings.ChooseAfterAbsenceAsync(
            Guid.NewGuid(), id, clinic.BranchId, clinic.SessionId, day, At(day, 10).StartUtc);
        (await StatusAsync(clinic, id)).ShouldBe(AppointmentStatus.Confirmed);
    }

    [Fact]
    public async Task It_Is_Only_About_What_The_Doctor_Chose_And_Only_In_Their_Clinic()
    {
        var clinic = await CreateOpenClinicAsync();
        var other = await CreateOpenClinicAsync();
        using (ActFor(clinic))
        {
            await Should.ThrowAsync<EntityNotFoundException>(() => Absences.CreateAsync(
                clinic.DoctorId, WholeMonday with { BranchIds = new[] { other.BranchId } }, 0));
            await SaveAsync(clinic, WholeMonday with { SessionIds = new[] { clinic.SessionId } });
            await RefusedAsync(BookingRefusal.NotAvailable, () => HoldAsync(clinic, 10));
        }

        using var session = ActFor(other);
        await HoldAsync(other, 10);
        var id = await InUnitOfWorkAsync(async () =>
            await (await ContextAsync()).EmergencyClosureEvents.IgnoreQueryFilters()
                .Where(e => e.TenantId == clinic.TenantId).Select(e => e.Id).SingleAsync());
        await Should.ThrowAsync<EntityNotFoundException>(() => Absences.EndAsync(other.DoctorId, id, null));
    }

    private static AbsenceDetails WholeMonday => Day(At(Monday, 0).StartUtc, At(Monday.AddDays(1), 0).StartUtc);

    private static AbsenceDetails Day(DateTime? from, DateTime? to)
    {
        return new AbsenceDetails("Ill", from, to.Value, Array.Empty<int>(), Array.Empty<int>());
    }

    private async Task SaveAsync(Clinic clinic, AbsenceDetails details)
    {
        var counted = await Absences.CreateAsync(clinic.DoctorId, details, 0);
        if (counted.EventId == null)
        {
            (await Absences.CreateAsync(clinic.DoctorId, details, counted.AppointmentCount)).EventId.ShouldNotBeNull();
        }
    }

    private async Task<long> BookedAsync(
        Clinic clinic, int hour, AppointmentStatus status = AppointmentStatus.Confirmed, int minute = 0)
    {
        var id = await IdAsync(clinic, await BookByClinicAsync(Choice(clinic, hour, minute)));
        await InClinicAsync(clinic, async c => (await c.Appointments.SingleAsync(a => a.Id == id)).Status = status);

        return id;
    }

    private Task ChooseAsync(Clinic clinic, long id, int hour, Guid? key = null)
    {
        return Bookings.ChooseAfterAbsenceAsync(
            key ?? Guid.NewGuid(), id, clinic.BranchId, clinic.SessionId, NextMonday, At(NextMonday, hour).StartUtc);
    }

    private static SlotChoice On(Clinic clinic, DateOnly day, int hour)
    {
        return new SlotChoice(
            clinic.DoctorId, clinic.BranchId, clinic.ServiceId, clinic.SessionId, day, At(day, hour).StartUtc);
    }

    private void SetTime(DateOnly day, int hour, int minute)
    {
        Time.Offset = At(day, hour, minute).StartUtc.Value.AddSeconds(1) - DateTime.UtcNow;
    }

    private Task<int> EventAsync(Clinic clinic)
    {
        return InClinicAsync(clinic, c => c.EmergencyClosureEvents.OrderBy(e => e.Id).Select(e => e.Id).FirstAsync());
    }

    private Task<long> IdAsync(Clinic clinic, string number)
    {
        return InClinicAsync(clinic, c => c.Appointments.Where(a => a.Number == number).Select(a => a.Id).SingleAsync());
    }

    private Task<Appointment> AppointmentAsync(Clinic clinic, long id)
    {
        return InClinicAsync(clinic, c => c.Appointments.AsNoTracking().SingleAsync(a => a.Id == id));
    }

    private async Task<AppointmentStatus> StatusAsync(Clinic clinic, long id)
    {
        return (await AppointmentAsync(clinic, id)).Status;
    }

    private Task<EmergencyClosureAppointment> RowAsync(Clinic clinic, long id)
    {
        return InClinicAsync(clinic, c => c.EmergencyClosureAppointments.AsNoTracking().SingleAsync(r => r.AppointmentId == id));
    }

    private Task<int> MessagesAsync(Clinic clinic, long id, PatientMessage message)
    {
        var payload = $"\"AppointmentId\":{id},\"Message\":{(int)message}}}";

        return InUnitOfWorkAsync(async () =>
            await (await ContextAsync()).OutboxMessages.IgnoreQueryFilters().CountAsync(m => m.PayloadJson.Contains(payload)));
    }
}
