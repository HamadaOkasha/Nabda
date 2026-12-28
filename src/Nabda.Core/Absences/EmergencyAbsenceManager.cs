using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Locking;
using Nabda.Outbox;
using Nabda.Queue;
using Nabda.Scheduling;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Absences;

/// <param name="StartUtc">Null for now.</param>
/// <param name="BranchIds">With <paramref name="SessionIds"/> what it is about. If both are empty, everything.</param>
public record AbsenceDetails(
    string Reason, DateTime? StartUtc, DateTime EndUtc, IReadOnlyCollection<int> BranchIds,
    IReadOnlyCollection<int> SessionIds);

/// <param name="EventId">Null if nothing was saved, because the caller has to confirm the count first.</param>
/// <param name="AppointmentCount">How many appointments lose their time.</param>
/// <param name="PresentCount">Those of them whose patients are in the clinic now, and are sent home.</param>
public record AbsenceResult(int? EventId, int AppointmentCount, int PresentCount);

/// <summary>
/// Records that the doctor cannot be there. Appointments are neither cancelled nor moved by it: they lose their time,
/// their patients are told, and each patient chooses another time or a refund. Call it outside a unit of work.
/// </summary>
public class EmergencyAbsenceManager : DomainService
{
    private readonly BookingTransaction _transaction;
    private readonly AbsenceRecords _records;
    private readonly AppointmentManager _appointmentManager;
    private readonly BookedSlotGuard _guard;
    private readonly AvailabilityManager _availability;
    private readonly BookingManager _bookings;
    private readonly QueueManager _queueManager;
    private readonly IAppLock _appLock;
    private readonly IOutbox _outbox;
    private readonly IRepository<EmergencyClosureEvent> _events;
    private readonly IRepository<EmergencyClosureTarget> _targets;
    private readonly IRepository<EmergencyClosureAppointment, long> _rows;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<QueueEntry, long> _queue;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<Branch> _branches;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public EmergencyAbsenceManager(
        BookingTransaction transaction,
        AbsenceRecords records,
        AppointmentManager appointmentManager,
        BookedSlotGuard guard,
        AvailabilityManager availability,
        BookingManager bookings,
        QueueManager queueManager,
        IAppLock appLock,
        IOutbox outbox,
        IRepository<EmergencyClosureEvent> events,
        IRepository<EmergencyClosureTarget> targets,
        IRepository<EmergencyClosureAppointment, long> rows,
        IRepository<Appointment, long> appointments,
        IRepository<QueueEntry, long> queue,
        IRepository<ScheduleSession> sessions,
        IRepository<Branch> branches)
    {
        _transaction = transaction;
        _records = records;
        _appointmentManager = appointmentManager;
        _guard = guard;
        _availability = availability;
        _bookings = bookings;
        _queueManager = queueManager;
        _appLock = appLock;
        _outbox = outbox;
        _events = events;
        _targets = targets;
        _rows = rows;
        _appointments = appointments;
        _queue = queue;
        _sessions = sessions;
        _branches = branches;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// Saves the absence with everything it touches, or only counts that. No booking can come in between. Sent again, it
    /// returns the absence that the first request saved.
    /// </summary>
    /// <param name="confirmedCount">Of the appointments that the caller was shown. Another count is not saved.</param>
    public Task<AbsenceResult> CreateAsync(int doctorId, AbsenceDetails details, int confirmedCount)
    {
        return RunAsync(doctorId, async context =>
        {
            var start = details.StartUtc > context.Now ? details.StartUtc.Value : context.Now;
            if (string.IsNullOrWhiteSpace(details.Reason) || details.EndUtc <= start ||
                details.EndUtc - start > TimeSpan.FromDays(EmergencyClosureEvent.MaxDays))
            {
                throw new UserFriendlyException(L("AbsenceInvalid", EmergencyClosureEvent.MaxDays));
            }

            var period = new AbsencePeriod(
                start, details.EndUtc, details.BranchIds.Distinct().ToList(), details.SessionIds.Distinct().ToList());
            await CheckTargetsAsync(doctorId, period);
            var saved = await FindSavedAsync(period);
            if (saved != null)
            {
                return new AbsenceResult(saved, await _rows.CountAsync(r => r.EventId == saved), 0);
            }

            var (affected, present) = await FindAffectedAsync(period, context.Now);
            if (affected.Count > 0 && affected.Count != confirmedCount)
            {
                return new AbsenceResult(null, affected.Count, present.Count);
            }

            var absence = new EmergencyClosureEvent
            {
                TenantId = context.TenantId, Reason = details.Reason.Trim(), StartUtc = start, EndUtc = details.EndUtc,
                OriginalEndUtc = details.EndUtc
            };
            await _events.InsertAndGetIdAsync(absence);
            await AddTargetsAsync(absence, period);
            foreach (var entry in present)
            {
                await _queueManager.SendHomeAsync(entry, context.Now);
            }

            foreach (var appointment in affected)
            {
                await _records.AttachAsync(absence.Id, appointment, AppointmentActor.Staff);
            }

            return new AbsenceResult(absence.Id, affected.Count, present.Count);
        });
    }

    /// <summary>
    /// The doctor is back earlier, or does not have to leave. Patients who have not decided yet get their old time again,
    /// if it is still to come and free, and are told. Doing it again changes nothing.
    /// </summary>
    /// <param name="endUtc">Null for now. A later end is another absence.</param>
    /// <returns>How many appointments have their time again.</returns>
    public Task<int> EndAsync(int doctorId, int eventId, DateTime? endUtc)
    {
        return RunAsync(doctorId, async context =>
        {
            var absence = await _events.GetAsync(eventId);
            if (absence.IsCancelled || absence.EndUtc <= context.Now)
            {
                return endUtc == null ? 0 : throw new UserFriendlyException(L("AbsenceIsOver"));
            }

            if (endUtc != null && (endUtc <= context.Now || endUtc <= absence.StartUtc || endUtc >= absence.EndUtc))
            {
                throw new UserFriendlyException(L("AbsenceEndInvalid"));
            }

            if (endUtc == null && absence.StartUtc >= context.Now)
            {
                absence.IsCancelled = true;
            }
            else
            {
                absence.EndUtc = endUtc ?? context.Now;
            }

            (absence.ChangedAt, absence.ChangedByUserId) = (context.Now, AbpSession.UserId);
            await CurrentUnitOfWork.SaveChangesAsync();

            var restored = 0;
            // Also what an earlier absence took, if only this one still stood in the way
            foreach (var row in await _rows.GetAllListAsync(r => r.Outcome == null))
            {
                restored += await TryRestoreAsync(context, row) ? 1 : 0;
            }

            return restored;
        });
    }

    private async Task<bool> TryRestoreAsync(BookingContext context, EmergencyClosureAppointment row)
    {
        var appointment = await _appointments.GetAsync(row.AppointmentId);
        if (appointment.IsWalkIn || await _bookings.GetStartAsync(appointment) <= context.Now ||
            !await IsFreeAsync(context, appointment) || await _guard.IsTakenAsync(context, appointment, appointment.Id))
        {
            return false;
        }

        await _appointmentManager.ConfirmRescheduledAsync(
            context, appointment.Id, AppointmentActor.Staff, to: row.ResumeStatus);
        // They were told of another time than the one they have now
        (appointment.ContactedAt, appointment.ContactedByUserId) = (null, null);
        _records.Close(row, AbsenceOutcome.Restored, AppointmentActor.Staff, context.Now, appointment);
        // The next one must see that this time is taken
        await CurrentUnitOfWork.SaveChangesAsync();
        await _outbox.EnqueueAsync(PatientNotification.Type, new PatientNotification.Payload(
            appointment.Id,
            row.ResumeStatus == AppointmentStatus.Confirmed ? PatientMessage.Confirmed : PatientMessage.Received));

        return true;
    }

    /// <summary>With all that can take a time: another absence, a leave, or a session or branch that changed since.</summary>
    private async Task<bool> IsFreeAsync(BookingContext context, Appointment appointment)
    {
        try
        {
            var availability = await _availability.LoadAsync(new AvailabilityQuery(
                context.DoctorId, appointment.BranchId, appointment.ServiceId, appointment.SessionDate,
                appointment.SessionDate.AddDays(1), SlotChannel.Clinic, context.Now, WithoutAppointmentId: appointment.Id,
                OriginalAppointmentId: appointment.OriginalAppointmentId));

            return SlotCalculator.GetSlot(availability.Request, appointment.ScheduleSessionId, appointment.SessionDate,
                appointment.StartUtc)?.IsAvailable == true;
        }
        catch (EntityNotFoundException)
        {
            return false;
        }
    }

    private Task<T> RunAsync<T>(int doctorId, Func<BookingContext, Task<T>> work)
    {
        return _transaction.RunExclusiveAsync(doctorId, async context =>
        {
            await _appLock.AcquireAsync(AppLockNames.Queue(context.TenantId), BookingTransaction.LockTimeout);
            return await work(context);
        });
    }

    /// <summary>
    /// Open appointments in the period and, if it has begun, everyone who waits in the clinic, also those whose time has
    /// passed. Not the one who is with the doctor. Tracked, earliest first.
    /// </summary>
    private async Task<(List<Appointment> Affected, List<QueueEntry> Present)> FindAffectedAsync(
        AbsencePeriod period, DateTime now)
    {
        var (from, to) = (EgyptTime.Today(period.FromUtc).AddDays(-1), EgyptTime.Today(period.ToUtc));
        var open = await (await _appointments.GetAllAsync())
            .Where(a => a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed)
            .Where(a => a.SessionDate >= from && a.SessionDate <= to)
            .OrderBy(a => a.SessionDate).ThenBy(a => a.StartUtc).ThenBy(a => a.Id)
            .ToListAsync();
        var sessionIds = open.Select(a => a.ScheduleSessionId).Distinct().ToList();
        var sessions = await (await _sessions.GetAllAsync()).AsNoTracking()
            .Where(s => sessionIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id);
        var entries = await (await _queue.GetAllAsync())
            .Where(e => e.QueueDate >= from && e.QueueDate <= to).ToDictionaryAsync(e => e.AppointmentId);

        var affected = open.Where(IsAffected).ToList();

        return (affected, affected.Select(a => entries.GetValueOrDefault(a.Id)).Where(e => e?.IsPresent == true).ToList());

        bool IsAffected(Appointment appointment)
        {
            var entry = entries.GetValueOrDefault(appointment.Id);
            if (entry?.Status is QueueStatus.InConsultation or QueueStatus.Completed)
            {
                return false;
            }

            var session = sessions.GetValueOrDefault(appointment.ScheduleSessionId);

            return AbsenceRecords.Covers(period, appointment, session) ||
                   entry?.IsPresent == true && period.FromUtc <= now &&
                   period.AppliesTo(appointment.BranchId, appointment.ScheduleSessionId);
        }
    }

    /// <summary>The same absence, saved by a request whose answer was lost.</summary>
    private async Task<int?> FindSavedAsync(AbsencePeriod period)
    {
        return (await _records.GetPeriodsAsync(period.FromUtc, period.ToUtc))
            .Where(p => p.Value.ToUtc == period.ToUtc && p.Value.FromUtc <= period.FromUtc &&
                        p.Value.BranchIds.ToHashSet().SetEquals(period.BranchIds) &&
                        p.Value.SessionIds.ToHashSet().SetEquals(period.SessionIds))
            .Select(p => (int?)p.Key).FirstOrDefault();
    }

    private async Task CheckTargetsAsync(int doctorId, AbsencePeriod period)
    {
        var branches = await _branches.CountAsync(b => b.OwnerDoctorId == doctorId && period.BranchIds.Contains(b.Id));
        var sessions = await _sessions.CountAsync(s => s.OwnerDoctorId == doctorId && period.SessionIds.Contains(s.Id));
        if (branches != period.BranchIds.Count || sessions != period.SessionIds.Count)
        {
            var type = branches != period.BranchIds.Count ? typeof(Branch) : typeof(ScheduleSession);
            throw new EntityNotFoundException(type, null);
        }
    }

    private async Task AddTargetsAsync(EmergencyClosureEvent absence, AbsencePeriod period)
    {
        var targets = period.BranchIds.Select(id => new EmergencyClosureTarget { BranchId = id })
            .Concat(period.SessionIds.Select(id => new EmergencyClosureTarget { ScheduleSessionId = id }));
        foreach (var target in targets)
        {
            (target.TenantId, target.EventId) = (absence.TenantId, absence.Id);
            await _targets.InsertAsync(target);
        }
    }
}
