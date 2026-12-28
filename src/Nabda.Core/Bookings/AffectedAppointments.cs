using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Absences;
using Nabda.Scheduling;
using Nabda.Timing;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>What a change of the setup touches. The given parts narrow each other.</summary>
/// <param name="Period">A leave or closure that is about to be saved.</param>
public record AppointmentScope(
    int? BranchId = null,
    int? ServiceId = null,
    int? ScheduleSessionId = null,
    ScheduleException Period = null);

/// <summary>
/// The future appointments of the current clinic that a change of its setup touches. Before acting on the answer, take
/// <see cref="Locking.AppLockNames.Doctor"/> exclusively, which keeps bookings out until the change is saved.
/// </summary>
public class AffectedAppointments : DomainService, IAffectedAppointments
{
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<ScheduleException> _exceptions;
    private readonly IRepository<EmergencyClosureAppointment, long> _absences;

    public AffectedAppointments(
        IRepository<Appointment, long> appointments,
        IRepository<ScheduleSession> sessions,
        IRepository<ScheduleException> exceptions,
        IRepository<EmergencyClosureAppointment, long> absences)
    {
        _appointments = appointments;
        _sessions = sessions;
        _exceptions = exceptions;
        _absences = absences;
    }

    public Task<IReadOnlyList<long>> GetFutureAsync(int? branchId, int? serviceId)
    {
        return GetFutureAsync(new AppointmentScope(BranchId: branchId, ServiceId: serviceId));
    }

    public async Task<IReadOnlyList<long>> GetFutureAsync(AppointmentScope scope)
    {
        return (await GetAsync(scope)).Select(a => a.Id).ToList();
    }

    public async Task<bool> HasUnfinishedAsync(int scheduleSessionId)
    {
        var yesterday = EgyptTime.Today(Clock.Now).AddDays(-1);

        return await (await _appointments.GetAllAsync()).AnyAsync(a =>
            a.ScheduleSessionId == scheduleSessionId && a.SessionDate >= yesterday &&
            Appointment.OpenStatuses.Contains(a.Status));
    }

    public async Task ForgetContactedAsync(IReadOnlyList<long> appointmentIds)
    {
        var told = await (await _appointments.GetAllAsync())
            .Where(a => a.ContactedAt != null && appointmentIds.Contains(a.Id)).ToListAsync();
        if (told.Count == 0)
        {
            return;
        }

        // Another leave still takes these, and it is the one that the patient knows about
        var known = (await GetWithoutDoctorAsync()).Select(a => a.Id).ToHashSet();
        foreach (var appointment in told.Where(a => !known.Contains(a.Id)))
        {
            (appointment.ContactedAt, appointment.ContactedByUserId) = (null, null);
        }
    }

    /// <summary>Not tracked, earliest first. Empty before payment, when there are no appointments.</summary>
    public async Task<List<Appointment>> GetAsync(AppointmentScope scope)
    {
        var query = await GetComingAsync();
        var period = scope.Period;
        foreach (var branchId in new[] { scope.BranchId, period?.BranchId }.OfType<int>())
        {
            query = query.Where(a => a.BranchId == branchId);
        }

        foreach (var sessionId in new[] { scope.ScheduleSessionId, period?.ScheduleSessionId }.OfType<int>())
        {
            query = query.Where(a => a.ScheduleSessionId == sessionId);
        }

        if (scope.ServiceId != null)
        {
            query = query.Where(a => a.ServiceId == scope.ServiceId);
        }

        if (period != null)
        {
            // A period with times can reach into the sessions of the neighbouring days.
            var (from, to) = (period.FromDate.AddDays(-1), period.ToDate.AddDays(1));
            query = query.Where(a => a.SessionDate >= from && a.SessionDate <= to);
        }

        var appointments = await query.OrderBy(a => a.SessionDate).ThenBy(a => a.StartUtc).ToListAsync();

        return period == null ? appointments : await InPeriodsAsync(appointments, new[] { period });
    }

    /// <summary>
    /// Those that the doctor will not be there for: a leave or closure was saved after they were booked, or an emergency
    /// absence took their time. They stay here until the patient chooses, or the clinic moves or cancels them. Not
    /// tracked, earliest first.
    /// </summary>
    public async Task<List<Appointment>> GetWithoutDoctorAsync()
    {
        var waiting = (await _absences.GetAllAsync()).Where(r => r.Outcome == null).Select(r => r.AppointmentId);
        var lost = await (await _appointments.GetAllAsync()).AsNoTracking()
            .Where(a => a.Status == AppointmentStatus.ReschedulingPending && waiting.Contains(a.Id)).ToListAsync();

        return lost.Concat((await GetOnLeaveAsync()).Where(a => lost.All(l => l.Id != a.Id)))
            .OrderBy(a => a.SessionDate).ThenBy(a => a.StartUtc).ThenBy(a => a.Id).ToList();
    }

    private async Task<List<Appointment>> GetOnLeaveAsync()
    {
        var yesterday = EgyptTime.Today(Clock.Now).AddDays(-1);
        var periods = await (await _exceptions.GetAllAsync()).AsNoTracking().Where(e => e.ToDate >= yesterday).ToListAsync();
        if (periods.Count == 0)
        {
            return new List<Appointment>();
        }

        var (from, to) = (periods.Min(p => p.FromDate).AddDays(-1), periods.Max(p => p.ToDate).AddDays(1));
        var appointments = await (await GetComingAsync())
            .Where(a => a.SessionDate >= from && a.SessionDate <= to)
            .OrderBy(a => a.SessionDate).ThenBy(a => a.StartUtc).ThenBy(a => a.Id)
            .ToListAsync();

        return await InPeriodsAsync(appointments, periods);
    }

    private async Task<IQueryable<Appointment>> GetComingAsync()
    {
        var now = Clock.Now;
        // A session that runs past midnight has yesterday's date
        var yesterday = EgyptTime.Today(now).AddDays(-1);

        return (await _appointments.GetAllAsync())
            .AsNoTracking()
            .Where(a => a.Status == AppointmentStatus.Pending ||
                        a.Status == AppointmentStatus.Confirmed ||
                        a.Status == AppointmentStatus.ReschedulingPending)
            .Where(a => a.EndUtc > now || (a.EndUtc == null && a.SessionDate >= yesterday));
    }

    /// <summary>By the same date rule as the places that the periods take away (<see cref="SlotCalculator"/>).</summary>
    private async Task<List<Appointment>> InPeriodsAsync(
        List<Appointment> appointments, IReadOnlyCollection<ScheduleException> periods)
    {
        var ids = appointments.Select(a => a.ScheduleSessionId).Distinct().ToList();
        var sessions = await (await _sessions.GetAllAsync())
            .AsNoTracking()
            .Where(s => ids.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id);

        return appointments.Where(a => periods.Any(period => IsIn(a, period))).ToList();

        bool IsIn(Appointment a, ScheduleException period)
        {
            if ((period.BranchId != null && period.BranchId != a.BranchId) ||
                (period.ScheduleSessionId != null && period.ScheduleSessionId != a.ScheduleSessionId))
            {
                return false;
            }

            // Without a time, the date alone tells.
            if (period.StartTime == null || a.StartUtc == null)
            {
                return a.SessionDate >= period.FromDate && a.SessionDate <= period.ToDate;
            }

            return SlotCalculator.GetAwayPeriods(period, sessions[a.ScheduleSessionId], a.SessionDate)
                .Any(p => p.From < a.EndUtc && a.StartUtc < p.To);
        }
    }
}
