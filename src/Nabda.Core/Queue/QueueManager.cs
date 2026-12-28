using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.FollowUps;
using Nabda.Locking;
using Nabda.Offline;
using Nabda.Outbox;
using Nabda.Scheduling;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Queue;

/// <param name="Missed">Did not come.</param>
/// <param name="Left">Came, but went away before the visit.</param>
/// <param name="Unanswered">Online requests that the clinic never approved.</param>
public record ClosedSession(int Missed, int Left, int Unanswered);

/// <summary>
/// The patients who are in the clinic, one queue for each session and day. Call it outside a unit of work, like
/// <see cref="BookingManager"/>: each step runs under the booking locks of the day, so that a patient cannot be called
/// twice or cancel while they are being seen.
/// </summary>
public class QueueManager : DomainService
{
    private const int MaxSkips = 2;

    /// <summary>How long after its end a night session can still be worked on.</summary>
    private static readonly TimeSpan AfterMidnight = TimeSpan.FromHours(3);

    private static readonly IReadOnlyDictionary<QueueStatus, QueueStatus[]> Transitions =
        new Dictionary<QueueStatus, QueueStatus[]>
        {
            [QueueStatus.Waiting] = new[] { QueueStatus.Called, QueueStatus.InConsultation, QueueStatus.Left },
            [QueueStatus.Called] = new[]
            {
                QueueStatus.InConsultation, QueueStatus.Skipped, QueueStatus.Left, QueueStatus.Waiting
            },
            [QueueStatus.Skipped] = new[]
            {
                // They are here after all
                QueueStatus.Called, QueueStatus.InConsultation, QueueStatus.Left, QueueStatus.Waiting
            },
            // Back to waiting if the wrong patient was started
            [QueueStatus.InConsultation] = new[] { QueueStatus.Completed, QueueStatus.Waiting },
            // They came back
            [QueueStatus.Left] = new[] { QueueStatus.Waiting }
        };

    private readonly BookingTransaction _transaction;
    private readonly AppointmentManager _appointmentManager;
    private readonly FollowUpManager _followUps;
    private readonly DeviceManager _devices;
    private readonly IAppLock _appLock;
    private readonly IOutbox _outbox;
    private readonly IRepository<QueueEntry, long> _entries;
    private readonly IRepository<QueueStatusHistory, long> _history;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<DoctorSettings> _settings;

    public QueueManager(
        BookingTransaction transaction,
        AppointmentManager appointmentManager,
        FollowUpManager followUps,
        DeviceManager devices,
        IAppLock appLock,
        IOutbox outbox,
        IRepository<QueueEntry, long> entries,
        IRepository<QueueStatusHistory, long> history,
        IRepository<Appointment, long> appointments,
        IRepository<ScheduleSession> sessions,
        IRepository<DoctorSettings> settings)
    {
        _transaction = transaction;
        _appointmentManager = appointmentManager;
        _followUps = followUps;
        _devices = devices;
        _appLock = appLock;
        _outbox = outbox;
        _entries = entries;
        _history = history;
        _appointments = appointments;
        _sessions = sessions;
        _settings = settings;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// The patient is here. Doing it again changes nothing. Someone who was counted as missed today, or who had left, is
    /// put back.
    /// </summary>
    /// <param name="offlineNumber">The number that a device gave the patient while it was offline.</param>
    /// <returns>The ID of the entry.</returns>
    public async Task<long> CheckInAsync(int doctorId, long appointmentId, int? offlineNumber = null)
    {
        var current = await _transaction.ReadAsync(() => _appointments.GetAsync(appointmentId));
        var dates = BookingDates.For(current.SessionDate, current.StartUtc, current.BlockedUntilUtc);

        return await RunAsync(doctorId, dates, async context =>
        {
            var appointment = await _appointments.GetAsync(appointmentId);
            // Another request may have moved it since the dates were read
            context.RequireLocked(appointment.SessionDate, appointment.StartUtc, appointment.BlockedUntilUtc);
            await RequireTodayAsync(appointment.ScheduleSessionId, appointment.SessionDate, context.At);

            var entry = await _entries.FirstOrDefaultAsync(e => e.AppointmentId == appointmentId);
            if (entry != null && (entry.Status != QueueStatus.Left || entry.EndTime > context.At))
            {
                if (offlineNumber != null && entry.IsFor(appointment.ScheduleSessionId, appointment.SessionDate))
                {
                    // Two devices were offline, and this one is the second to say so
                    entry.OfflineNumber ??= offlineNumber;
                    entry.CheckInTime = context.At < entry.CheckInTime ? context.At : entry.CheckInTime;
                }

                return entry.Id;
            }

            if (appointment.Status == AppointmentStatus.NoShow)
            {
                await _appointmentManager.CorrectNoShowAsync(context, appointment, AppointmentActor.Staff);
            }

            if (appointment.Status != AppointmentStatus.Confirmed)
            {
                throw new UserFriendlyException(L("QueueAppointmentNotConfirmed"));
            }

            if (entry != null)
            {
                if (!entry.IsFor(appointment.ScheduleSessionId, appointment.SessionDate))
                {
                    // They left, and the appointment moved since: this is another queue
                    entry.BranchId = appointment.BranchId;
                    entry.ScheduleSessionId = appointment.ScheduleSessionId;
                    entry.QueueDate = appointment.SessionDate;
                    entry.QueueNumber = await GetNextNumberAsync(appointment);
                    entry.OfflineNumber = null;
                    (entry.IsUrgent, entry.UrgentReason) = (false, null);
                }

                entry.CheckInTime = context.At;
                entry.OfflineNumber = offlineNumber ?? entry.OfflineNumber;
                (entry.SkipCount, entry.SkippedTime) = (0, null);
                await SetStatusAsync(entry, QueueStatus.Waiting, context.At);

                return entry.Id;
            }

            entry = new QueueEntry
            {
                TenantId = context.TenantId,
                AppointmentId = appointmentId,
                BranchId = appointment.BranchId,
                ScheduleSessionId = appointment.ScheduleSessionId,
                QueueDate = appointment.SessionDate,
                QueueNumber = await GetNextNumberAsync(appointment),
                OfflineNumber = offlineNumber,
                CheckInTime = context.At
            };
            await _entries.InsertAndGetIdAsync(entry);
            await AddHistoryAsync(entry, null, context.At);

            return entry.Id;
        });
    }

    /// <returns>The ID of the entry that was called, or null if nobody is waiting.</returns>
    public Task<long?> CallNextAsync(int doctorId, int sessionId, DateOnly date)
    {
        return RunAsync(doctorId, new[] { date }, async context =>
        {
            var queue = await GetQueueAsync(sessionId, date);
            if (queue.Any(p => p.Entry.Status == QueueStatus.Called))
            {
                throw new UserFriendlyException(L("QueueAlreadyCalled"));
            }

            var settings = await _settings.FirstOrDefaultAsync(s => true) ?? new DoctorSettings();
            var next = QueueOrder.GetWaiting(queue, settings.LateAfterMinutes, context.At).FirstOrDefault()?.Entry;
            if (next != null)
            {
                await SetStatusAsync(next, QueueStatus.Called, context.At);
            }

            return next?.Id;
        });
    }

    /// <summary>
    /// Calls one patient, whoever is next: a device that was offline did so with the queue as it knew it.
    /// </summary>
    public Task CallAsync(int doctorId, long entryId)
    {
        return ChangeAsync(doctorId, entryId, QueueStatus.Called);
    }

    /// <summary>Only one patient of the doctor is in consultation, in all sessions and branches.</summary>
    public Task StartAsync(int doctorId, long entryId)
    {
        return ChangeAsync(doctorId, entryId, QueueStatus.InConsultation, async (_, _) =>
        {
            if (await (await _entries.GetAllAsync()).AnyAsync(e => e.Status == QueueStatus.InConsultation))
            {
                throw new UserFriendlyException(L("QueueConsultationOpen"));
            }
        });
    }

    /// <summary>Ends the visit, completes the appointment and gives its patient the follow-ups of the service.</summary>
    public Task FinishAsync(int doctorId, long entryId)
    {
        return ChangeAsync(doctorId, entryId, QueueStatus.Completed, async (context, entry) =>
        {
            var appointment = await _appointments.GetAsync(entry.AppointmentId);
            await _appointmentManager.ChangeStatusAsync(appointment, AppointmentStatus.Completed, AppointmentActor.Staff);
            await _followUps.GrantAsync(appointment, context.At);
        });
    }

    /// <summary>The patient did not answer the call. After the second time they count as gone.</summary>
    public Task SkipAsync(int doctorId, long entryId)
    {
        return RunAsync(doctorId, entryId, async (context, entry) =>
        {
            // Sent twice, it must not count twice
            if (entry.Status is QueueStatus.Skipped or QueueStatus.Left)
            {
                return;
            }

            await SetStatusAsync(
                entry, entry.SkipCount + 1 >= MaxSkips ? QueueStatus.Left : QueueStatus.Skipped, context.At);
        });
    }

    public Task LeaveAsync(int doctorId, long entryId)
    {
        return ChangeAsync(doctorId, entryId, QueueStatus.Left);
    }

    /// <summary>
    /// The doctor had to leave. Not for the one who is being seen. Only under the lock of the queue, which the caller holds.
    /// </summary>
    internal Task SendHomeAsync(QueueEntry entry, DateTime now)
    {
        return SetStatusAsync(entry, QueueStatus.Left, now);
    }

    /// <summary>The wrong patient was called or started: they wait again, in their place.</summary>
    public Task ReturnToWaitingAsync(int doctorId, long entryId)
    {
        return RunAsync(doctorId, entryId, async (context, entry) =>
        {
            if (entry.Status == QueueStatus.Waiting)
            {
                return;
            }

            if (entry.Status == QueueStatus.Left)
            {
                throw NotAllowed();
            }

            await SetStatusAsync(entry, QueueStatus.Waiting, context.At);
        });
    }

    /// <param name="reason">Null to take the mark away.</param>
    public Task SetUrgentAsync(int doctorId, long entryId, string reason)
    {
        return RunAsync(doctorId, entryId, (_, entry) =>
        {
            if (!entry.IsPresent)
            {
                throw NotAllowed();
            }

            entry.UrgentReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            entry.IsUrgent = entry.UrgentReason != null;

            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Ends the day of a session: who did not come has missed their appointment. Refused while someone waits, or while an
    /// appointment is still to come. Doing it again changes nothing.
    /// </summary>
    public Task<ClosedSession> CloseSessionAsync(int doctorId, int sessionId, DateOnly date)
    {
        return RunAsync(doctorId, new[] { date }, async context =>
        {
            var entries = await (await OfSessionAsync(sessionId, date)).ToDictionaryAsync(e => e.AppointmentId);
            if (entries.Values.Any(e =>
                    e.Status is QueueStatus.Waiting or QueueStatus.Called or QueueStatus.InConsultation))
            {
                throw new UserFriendlyException(L("QueueStillWaiting"));
            }

            var session = await _sessions.FirstOrDefaultAsync(sessionId);
            if (session != null)
            {
                // Someone may have come who only a device without internet knows of
                var devices = await _devices.GetUnsyncedAsync(session.BranchId, context.Now);
                if (devices.Count > 0)
                {
                    throw new UserFriendlyException(L("QueueDevicesOffline", string.Join("، ", devices)));
                }
            }

            var open = await (await _appointments.GetAllAsync())
                .Where(a => a.ScheduleSessionId == sessionId && a.SessionDate == date &&
                            (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed))
                .ToListAsync();
            var settings = await _settings.FirstOrDefaultAsync(s => true) ?? new DoctorSettings();
            var sessionEnd = ScheduleSession.GetEndUtc(session, date);
            if (open.Any(a => !entries.ContainsKey(a.Id) &&
                              (a.StartUtc?.AddMinutes(settings.LateAfterMinutes) ?? sessionEnd) > context.At))
            {
                throw new UserFriendlyException(L("QueueLaterAppointments"));
            }

            var (missed, left, unanswered) = (0, 0, 0);
            foreach (var appointment in open)
            {
                if (appointment.Status == AppointmentStatus.Pending)
                {
                    unanswered++;
                    await CloseAsync(appointment, AppointmentStatus.CancelledByDoctor, L("QueueReasonUnanswered"));
                    await _outbox.EnqueueAsync(PatientNotification.Type,
                        new PatientNotification.Payload(appointment.Id, PatientMessage.CancelledByClinic));
                }
                else if (entries.TryGetValue(appointment.Id, out var entry))
                {
                    left++;
                    if (entry.Status == QueueStatus.Skipped)
                    {
                        await SetStatusAsync(entry, QueueStatus.Left, context.At);
                    }

                    // They came, so it must not count as missed. For a deposit it is the same as not coming
                    appointment.KeepsPayment = appointment.KeepDeposit;
                    await CloseAsync(appointment, AppointmentStatus.CancelledByPatient, L("QueueReasonLeft"));
                }
                else
                {
                    missed++;
                    await CloseAsync(appointment, AppointmentStatus.NoShow, null);
                }
            }

            return new ClosedSession(missed, left, unanswered);
        });
    }

    private Task CloseAsync(Appointment appointment, AppointmentStatus status, string reason)
    {
        return _appointmentManager.ChangeStatusAsync(appointment, status, AppointmentActor.Staff, reason);
    }

    private async Task<List<QueuedPatient>> GetQueueAsync(int sessionId, DateOnly date)
    {
        var entries = await (await OfSessionAsync(sessionId, date)).ToListAsync();
        var appointments = await (await _appointments.GetAllAsync()).AsNoTracking()
            .Where(a => a.ScheduleSessionId == sessionId && a.SessionDate == date)
            .ToDictionaryAsync(a => a.Id);

        // Someone who left may have an appointment elsewhere by now
        return entries.Where(e => appointments.ContainsKey(e.AppointmentId))
            .Select(e => new QueuedPatient(e, appointments[e.AppointmentId]))
            .ToList();
    }

    private async Task<int> GetNextNumberAsync(Appointment appointment)
    {
        var last = await (await OfSessionAsync(appointment.ScheduleSessionId, appointment.SessionDate))
            .MaxAsync(e => (int?)e.QueueNumber);

        return (last ?? 0) + 1;
    }

    private async Task<IQueryable<QueueEntry>> OfSessionAsync(int sessionId, DateOnly date)
    {
        return (await _entries.GetAllAsync()).Where(e => e.ScheduleSessionId == sessionId && e.QueueDate == date);
    }

    private async Task RequireTodayAsync(int sessionId, DateOnly date, DateTime now)
    {
        if (!IsToday(await _sessions.FirstOrDefaultAsync(sessionId), date, now))
        {
            throw new UserFriendlyException(L("QueueNotToday"));
        }
    }

    /// <summary>
    /// Whether the reception still works on this day of the session. After midnight that is also yesterday's, if it runs
    /// that late, until some time after its end.
    /// </summary>
    public static bool IsToday(ScheduleSession session, DateOnly date, DateTime now)
    {
        var today = EgyptTime.Today(now);
        if (date != today.AddDays(-1))
        {
            return date == today;
        }

        var end = ScheduleSession.GetEndUtc(session, date);

        return EgyptTime.Today(end) == today && now < end + AfterMidnight;
    }

    /// <summary>Changes the status, or nothing if it already is this one.</summary>
    private Task ChangeAsync(
        int doctorId, long entryId, QueueStatus to, Func<BookingContext, QueueEntry, Task> check = null)
    {
        return RunAsync(doctorId, entryId, async (context, entry) =>
        {
            if (entry.Status == to)
            {
                return;
            }

            if (check != null)
            {
                await check(context, entry);
            }

            await SetStatusAsync(entry, to, context.At);
        });
    }

    private async Task RunAsync(int doctorId, long entryId, Func<BookingContext, QueueEntry, Task> work)
    {
        // The day of an entry never changes
        var date = (await _transaction.ReadAsync(() => _entries.GetAsync(entryId))).QueueDate;

        await RunAsync(doctorId, new[] { date }, async context =>
        {
            await work(context, await _entries.GetAsync(entryId));
            return true;
        });
    }

    private Task<T> RunAsync<T>(int doctorId, IReadOnlyCollection<DateOnly> dates, Func<BookingContext, Task<T>> work)
    {
        return _transaction.RunAsync(doctorId, dates, async context =>
        {
            // Two sessions of one doctor, also of two days, must not start a visit together
            await _appLock.AcquireAsync(AppLockNames.Queue(context.TenantId), BookingTransaction.LockTimeout);
            return await work(context);
        });
    }

    private async Task SetStatusAsync(QueueEntry entry, QueueStatus to, DateTime now)
    {
        var from = entry.Status;
        if (!Transitions.TryGetValue(from, out var allowed) || !allowed.Contains(to))
        {
            throw NotAllowed();
        }

        entry.Status = to;
        switch (to)
        {
            case QueueStatus.Waiting:
                (entry.CalledTime, entry.StartTime, entry.EndTime) = (null, null, null);
                break;
            case QueueStatus.Called:
                entry.CalledTime = now;
                break;
            case QueueStatus.InConsultation:
                entry.CalledTime ??= now;
                entry.StartTime = now;
                break;
            case QueueStatus.Skipped:
                entry.SkipCount++;
                entry.SkippedTime = now;
                break;
            default:
                entry.EndTime = now;
                break;
        }

        await AddHistoryAsync(entry, from, now);
    }

    private Task AddHistoryAsync(QueueEntry entry, QueueStatus? from, DateTime time)
    {
        return _history.InsertAsync(new QueueStatusHistory
        {
            TenantId = entry.TenantId, QueueEntryId = entry.Id, FromStatus = from, ToStatus = entry.Status,
            CreationTime = time
        });
    }

    private UserFriendlyException NotAllowed()
    {
        return new UserFriendlyException(L("QueueStatusChangeNotAllowed"));
    }
}
