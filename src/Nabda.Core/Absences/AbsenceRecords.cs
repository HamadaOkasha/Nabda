using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Outbox;
using Nabda.Scheduling;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Absences;

/// <summary>
/// What is written about absences, for those who book, move and cancel. It decides nothing itself, except which
/// appointments an absence covers.
/// </summary>
public class AbsenceRecords : DomainService
{
    /// <summary>Of one appointment. Someone who keeps looking does not fill the table.</summary>
    private const int MaxOffers = 30;

    /// <summary>Absences with no more than a weekend between them are one for a patient who looks for a time.</summary>
    private const int MaxDaysBetween = 2;

    private readonly IRepository<EmergencyClosureEvent> _events;
    private readonly IRepository<EmergencyClosureTarget> _targets;
    private readonly IRepository<EmergencyClosureAppointment, long> _rows;
    private readonly IRepository<EmergencyRescheduleOffer, long> _offers;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly AppointmentManager _appointmentManager;
    private readonly IOutbox _outbox;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public AbsenceRecords(
        IRepository<EmergencyClosureEvent> events,
        IRepository<EmergencyClosureTarget> targets,
        IRepository<EmergencyClosureAppointment, long> rows,
        IRepository<EmergencyRescheduleOffer, long> offers,
        IRepository<ScheduleSession> sessions,
        AppointmentManager appointmentManager,
        IOutbox outbox)
    {
        _events = events;
        _targets = targets;
        _rows = rows;
        _offers = offers;
        _sessions = sessions;
        _appointmentManager = appointmentManager;
        _outbox = outbox;
    }

    /// <summary>The absences of the current clinic that touch this time, by event.</summary>
    public async Task<Dictionary<int, AbsencePeriod>> GetPeriodsAsync(DateTime fromUtc, DateTime toUtc)
    {
        var events = await (await _events.GetAllAsync()).AsNoTracking()
            .Where(e => !e.IsCancelled && e.StartUtc < toUtc && e.EndUtc > fromUtc).ToListAsync();
        if (events.Count == 0)
        {
            return new Dictionary<int, AbsencePeriod>();
        }

        var ids = events.ConvertAll(e => e.Id);
        var targets = (await (await _targets.GetAllAsync()).AsNoTracking()
            .Where(t => ids.Contains(t.EventId)).ToListAsync()).ToLookup(t => t.EventId);

        return events.ToDictionary(e => e.Id, e => ToPeriod(e, targets[e.Id]));
    }

    public static AbsencePeriod ToPeriod(EmergencyClosureEvent absence, IEnumerable<EmergencyClosureTarget> targets)
    {
        var all = targets.ToList();

        return new AbsencePeriod(
            absence.StartUtc, absence.EndUtc, all.Select(t => t.BranchId).OfType<int>().ToList(),
            all.Select(t => t.ScheduleSessionId).OfType<int>().ToList());
    }

    /// <summary>By the same rule as the places that an absence takes away (<see cref="SlotCalculator"/>).</summary>
    /// <param name="session">Of the appointment, or null if it was deleted.</param>
    public static bool Covers(AbsencePeriod period, Appointment appointment, ScheduleSession session)
    {
        return period.AppliesTo(appointment.BranchId, appointment.ScheduleSessionId) &&
               (appointment.StartUtc != null
                   ? period.Overlaps(appointment.StartUtc.Value, appointment.EndUtc.Value)
                   : period.Overlaps(session, appointment.SessionDate));
    }

    /// <returns>What waits for a decision about this appointment, or null. Tracked.</returns>
    public Task<EmergencyClosureAppointment> FindOpenAsync(long appointmentId)
    {
        return _rows.FirstOrDefaultAsync(r => r.AppointmentId == appointmentId && r.Outcome == null);
    }

    /// <returns>
    /// When the doctor is back after the absence that took the time of this appointment, and after those that follow it
    /// closely. Null if it did not lose its time.
    /// </returns>
    public async Task<DateTime?> FindOpenEndAsync(long appointmentId)
    {
        var open = await (
                from row in await _rows.GetAllAsync()
                join absence in await _events.GetAllAsync() on row.EventId equals absence.Id
                where row.AppointmentId == appointmentId && row.Outcome == null
                select new { absence.EndUtc, row.OldBranchId })
            .FirstOrDefaultAsync();
        if (open == null)
        {
            return null;
        }

        var end = open.EndUtc;
        var later = (await GetPeriodsAsync(end, DateTime.MaxValue)).Values
            .Where(p => p.BranchIds.Count == 0 || p.BranchIds.Contains(open.OldBranchId)).OrderBy(p => p.FromUtc);
        foreach (var period in later.TakeWhile(p => p.FromUtc <= end.AddDays(MaxDaysBetween)))
        {
            end = period.ToUtc > end ? period.ToUtc : end;
        }

        return end;
    }

    /// <summary>
    /// Takes the time of an open appointment, which the current unit of work tracks, and tells the patient. Only under
    /// the locks of its time.
    /// </summary>
    internal async Task AttachAsync(int eventId, Appointment appointment, AppointmentActor actor)
    {
        await _rows.InsertAsync(new EmergencyClosureAppointment
        {
            TenantId = appointment.TenantId,
            EventId = eventId,
            AppointmentId = appointment.Id,
            ResumeStatus = appointment.Status,
            OldBranchId = appointment.BranchId,
            OldDate = appointment.LocalDate,
            OldStartTime = appointment.StartTime
        });
        (appointment.ContactedAt, appointment.ContactedByUserId) = (null, null);
        await _appointmentManager.ChangeStatusAsync(appointment, AppointmentStatus.ReschedulingPending, actor);
        await _outbox.EnqueueAsync(
            PatientNotification.Type, new PatientNotification.Payload(appointment.Id, PatientMessage.DoctorAway));
    }

    /// <summary>
    /// The absence that covers an appointment which was just made. That happens only for a time whose deposit the
    /// patient was already sending.
    /// </summary>
    internal async Task<int?> FindCoveringAsync(Appointment appointment)
    {
        var from = appointment.SessionDate.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var session = await _sessions.FirstOrDefaultAsync(appointment.ScheduleSessionId);
        var periods = await GetPeriodsAsync(from, from.AddDays(4));

        return periods.Where(p => Covers(p.Value, appointment, session)).Select(p => (int?)p.Key).FirstOrDefault();
    }

    /// <param name="appointment">As it is after the decision.</param>
    internal void Close(
        EmergencyClosureAppointment row, AbsenceOutcome outcome, AppointmentActor actor, DateTime now,
        Appointment appointment = null)
    {
        row.Outcome = outcome;
        row.DecidedAt = now;
        row.DecidedBy = actor;
        row.DecidedByUserId = actor == AppointmentActor.Staff ? AbpSession.UserId : null;
        if (appointment != null)
        {
            row.NewBranchId = appointment.BranchId;
            row.NewDate = appointment.LocalDate;
            row.NewStartTime = appointment.StartTime;
        }
    }

    /// <summary>Keeps what the patient was shown, each time once.</summary>
    public async Task AddOffersAsync(long appointmentId, IReadOnlyCollection<EmergencyRescheduleOffer> offers)
    {
        var row = await FindOpenAsync(appointmentId);
        if (row == null)
        {
            return;
        }

        var shown = await _offers.GetAllListAsync(o => o.ClosureAppointmentId == row.Id);
        var added = offers.Where(o => !shown.Any(s =>
                s.ScheduleSessionId == o.ScheduleSessionId && s.SessionDate == o.SessionDate && s.StartTime == o.StartTime))
            .Take(MaxOffers - shown.Count);
        foreach (var offer in added)
        {
            (offer.TenantId, offer.ClosureAppointmentId) = (row.TenantId, row.Id);
            await _offers.InsertAsync(offer);
        }
    }

    /// <summary>The clinic told the patient itself, or takes that back.</summary>
    public async Task SetContactedAsync(long appointmentId, DateTime? time, long? userId)
    {
        var row = await FindOpenAsync(appointmentId);
        if (row != null)
        {
            (row.ContactedAt, row.ContactedByUserId) = (time, userId);
        }
    }

    /// <summary>A message about the absence was sent. The first time counts.</summary>
    internal async Task SetNotifiedAsync(long appointmentId, DateTime now)
    {
        var row = await FindOpenAsync(appointmentId);
        if (row != null)
        {
            row.NotifiedAt ??= now;
        }
    }
}
