using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Services;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Scheduling;

public record BreakTimes(TimeOnly StartTime, TimeOnly EndTime);

/// <summary>What the doctor writes about a session. The branch of a session never changes.</summary>
/// <param name="ServiceIds">Empty means all services of the branch.</param>
public record SessionDetails(
    DayOfWeek DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    ScheduleMode Mode,
    int SlotMinutes,
    int? Capacity,
    int ClinicReservedSlots,
    bool OnlineBookingEnabled,
    DateOnly ValidFrom,
    DateOnly? ValidTo,
    IReadOnlyCollection<BreakTimes> Breaks,
    IReadOnlyCollection<int> ServiceIds);

/// <summary>
/// The rules of the sessions, breaks, leave and closures. Call the methods that change one only after
/// <see cref="Doctors.DoctorAccess.CheckForChangeAsync"/>: its lock keeps other changes and bookings out.
/// </summary>
public class ScheduleManager : DomainService
{
    /// <summary>Sessions and exceptions that have not ended, of one doctor.</summary>
    public const int MaxSessions = 100;
    public const int MaxExceptions = 200;

    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<ScheduleBreak> _breaks;
    private readonly IRepository<SessionService> _sessionServices;
    private readonly IRepository<ScheduleException> _exceptions;
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<Service> _services;
    private readonly IAffectedAppointments _affectedAppointments;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public ScheduleManager(
        IRepository<ScheduleSession> sessions,
        IRepository<ScheduleBreak> breaks,
        IRepository<SessionService> sessionServices,
        IRepository<ScheduleException> exceptions,
        IRepository<Branch> branches,
        IRepository<Service> services,
        IAffectedAppointments affectedAppointments)
    {
        _sessions = sessions;
        _breaks = breaks;
        _sessionServices = sessionServices;
        _exceptions = exceptions;
        _branches = branches;
        _services = services;
        _affectedAppointments = affectedAppointments;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <exception cref="EntityNotFoundException">The branch or a service is not this doctor's.</exception>
    public async Task<ScheduleSession> CreateSessionAsync(int doctorId, int branchId, SessionDetails details)
    {
        await CheckBranchAsync(doctorId, branchId);

        var today = EgyptTime.Today(Clock.Now);
        if (await _sessions.CountAsync(s =>
                s.OwnerDoctorId == doctorId && (s.ValidTo == null || s.ValidTo >= today)) >= MaxSessions)
        {
            throw new UserFriendlyException(L("SessionLimitReached", MaxSessions));
        }

        var session = new ScheduleSession
        {
            OwnerDoctorId = doctorId, TenantId = AbpSession.TenantId, BranchId = branchId
        };
        await CheckAsync(session, details);
        await CheckServicesAsync(doctorId, details.ServiceIds);

        Set(session, details);
        await _sessions.InsertAndGetIdAsync(session);
        await AddBreaksAsync(session, details.Breaks);
        await AddServicesAsync(session, details.ServiceIds.Distinct());

        return session;
    }

    /// <summary>
    /// Appointments keep their time when a session changes. The caller has to confirm how many there are, unless only
    /// the number of places or online booking changes, which is for new bookings only.
    /// </summary>
    public async Task<ChangeResult> UpdateSessionAsync(ScheduleSession session, SessionDetails details, int confirmedCount)
    {
        await CheckAsync(session, details);

        var breaks = await _breaks.GetAllListAsync(b => b.ScheduleSessionId == session.Id);
        var links = await _sessionServices.GetAllListAsync(l => l.ScheduleSessionId == session.Id);
        var wantedServices = details.ServiceIds.Distinct().ToList();
        var newServices = wantedServices.Except(links.Select(l => l.ServiceId)).ToList();
        // A link to a service that was deleted since may stay: without any, the session would offer every service
        await CheckServicesAsync(session.OwnerDoctorId, newServices);

        var removedBreaks = breaks
            .Where(b => !details.Breaks.Contains(new BreakTimes(b.StartTime, b.EndTime))).ToList();
        var newBreaks = details.Breaks.Distinct()
            .Except(breaks.Select(b => new BreakTimes(b.StartTime, b.EndTime))).ToList();
        var removedLinks = links.Where(l => !wantedServices.Contains(l.ServiceId)).ToList();

        var movesTimes =
            session.DayOfWeek != details.DayOfWeek || session.Mode != details.Mode ||
            session.StartTime != details.StartTime || session.EndTime != details.EndTime ||
            session.ValidFrom != details.ValidFrom || session.ValidTo != details.ValidTo ||
            (details.Mode != ScheduleMode.DailyCapacity && session.SlotMinutes != details.SlotMinutes) ||
            newBreaks.Count > 0 ||
            (wantedServices.Count > 0 && (links.Count == 0 || removedLinks.Count > 0));
        if (movesTimes)
        {
            var result = ChangeResult.For(
                await _affectedAppointments.GetFutureAsync(new AppointmentScope(ScheduleSessionId: session.Id)),
                confirmedCount);
            if (!result.Saved)
            {
                return result;
            }
        }

        Set(session, details);
        foreach (var scheduleBreak in removedBreaks)
        {
            await _breaks.DeleteAsync(scheduleBreak);
        }

        foreach (var link in removedLinks)
        {
            await _sessionServices.DeleteAsync(link);
        }

        await AddBreaksAsync(session, newBreaks);
        await AddServicesAsync(session, newServices);

        return new ChangeResult(true, Array.Empty<long>());
    }

    public async Task DeleteSessionAsync(ScheduleSession session)
    {
        if (await _affectedAppointments.HasUnfinishedAsync(session.Id))
        {
            throw new UserFriendlyException(L("SessionHasAppointments"));
        }

        // Its breaks and links stay, as with a deleted branch: without its links, a session would offer every service
        await _exceptions.DeleteAsync(e => e.ScheduleSessionId == session.Id);
        await _sessions.DeleteAsync(session);
    }

    /// <summary>
    /// Saves a leave or closure. No appointment is cancelled: the caller has to confirm how many it touches, and the
    /// clinic contacts those patients.
    /// </summary>
    /// <exception cref="EntityNotFoundException">The branch or session is not this doctor's.</exception>
    public async Task<ChangeResult> CreateExceptionAsync(int doctorId, ScheduleException exception, int confirmedCount)
    {
        exception.OwnerDoctorId = doctorId;
        exception.TenantId = AbpSession.TenantId;
        exception.Reason = string.IsNullOrWhiteSpace(exception.Reason) ? null : exception.Reason.Trim();

        var error = exception.GetError();
        if (exception.FromDate < ScheduleSession.MinDate || exception.ToDate > ScheduleSession.MaxDate)
        {
            error = ScheduleError.InvalidDateRange;
        }

        Check(error);

        if (exception.BranchId != null)
        {
            await CheckBranchAsync(doctorId, exception.BranchId.Value);
        }

        if (exception.ScheduleSessionId != null && await _sessions.CountAsync(s =>
                s.Id == exception.ScheduleSessionId && s.OwnerDoctorId == doctorId &&
                (exception.BranchId == null || s.BranchId == exception.BranchId)) == 0)
        {
            throw new EntityNotFoundException(typeof(ScheduleSession), exception.ScheduleSessionId.Value);
        }

        var today = EgyptTime.Today(Clock.Now);
        if (await _exceptions.CountAsync(e => e.OwnerDoctorId == doctorId && e.ToDate >= today) >= MaxExceptions)
        {
            throw new UserFriendlyException(L("ExceptionLimitReached", MaxExceptions));
        }

        var result = ChangeResult.For(
            await _affectedAppointments.GetFutureAsync(new AppointmentScope(Period: exception)), confirmedCount);
        if (result.Saved)
        {
            await _affectedAppointments.ForgetContactedAsync(result.AffectedAppointmentIds);
            await _exceptions.InsertAndGetIdAsync(exception);
        }

        return result;
    }

    /// <summary>Refused if a session it cancelled would come back on top of an extra one.</summary>
    public async Task DeleteExceptionAsync(ScheduleException exception)
    {
        if (exception.StartTime == null)
        {
            var (from, to) = (exception.FromDate.AddDays(-1), exception.ToDate.AddDays(1));
            var sessions = await _sessions.GetAllListAsync(s =>
                s.OwnerDoctorId == exception.OwnerDoctorId && s.ValidFrom <= to && (s.ValidTo == null || s.ValidTo >= from));
            var others = await GetCancellationsAsync(exception.OwnerDoctorId, from, to);
            others.RemoveAll(e => e.Id == exception.Id);

            // Only a session on one date may stand where another is cancelled
            foreach (var extra in sessions.Where(s => s.IsOneDate))
            {
                if (sessions.Any(s => s.Id != extra.Id && SessionOverlap.Overlaps(extra, s, others)))
                {
                    throw new UserFriendlyException(L("ExceptionKeepsSessionsApart"));
                }
            }
        }

        await _exceptions.DeleteAsync(exception);
    }

    /// <summary>Refuses a session that cannot be, or that overlaps another of the doctor in any branch.</summary>
    private async Task CheckAsync(ScheduleSession session, SessionDetails details)
    {
        // Not the tracked session: what is refused must not be saved
        var changed = new ScheduleSession
        {
            Id = session.Id,
            OwnerDoctorId = session.OwnerDoctorId,
            BranchId = session.BranchId,
            Breaks = details.Breaks.Distinct()
                .Select(b => new ScheduleBreak { StartTime = b.StartTime, EndTime = b.EndTime }).ToList()
        };
        Set(changed, details);
        Check(changed.GetError());

        var from = changed.ValidFrom.AddDays(-1);
        var to = changed.ValidTo?.AddDays(1) ?? DateOnly.MaxValue;
        var others = await _sessions.GetAll().AsNoTracking()
            .Where(s => s.OwnerDoctorId == session.OwnerDoctorId && s.Id != session.Id)
            .Where(s => s.ValidFrom <= to && (s.ValidTo == null || s.ValidTo >= from))
            .ToListAsync();
        var cancellations = await GetCancellationsAsync(session.OwnerDoctorId, from, to);

        if (others.Any(other => SessionOverlap.Overlaps(changed, other, cancellations)))
        {
            throw new UserFriendlyException(L("SessionsOverlap"));
        }
    }

    /// <summary>The leave and closures without times, which cancel whole sessions.</summary>
    private async Task<List<ScheduleException>> GetCancellationsAsync(int doctorId, DateOnly from, DateOnly to)
    {
        return await _exceptions.GetAll().AsNoTracking()
            .Where(e => e.OwnerDoctorId == doctorId && e.StartTime == null && e.FromDate <= to && e.ToDate >= from)
            .ToListAsync();
    }

    private static void Set(ScheduleSession session, SessionDetails details)
    {
        session.DayOfWeek = details.DayOfWeek;
        session.StartTime = details.StartTime;
        session.EndTime = details.EndTime;
        session.Mode = details.Mode;
        session.SlotMinutes = details.Mode == ScheduleMode.DailyCapacity ? 0 : details.SlotMinutes;
        session.Capacity = details.Capacity;
        session.ClinicReservedSlots = details.ClinicReservedSlots;
        session.OnlineBookingEnabled = details.OnlineBookingEnabled;
        session.ValidFrom = details.ValidFrom;
        session.ValidTo = details.ValidTo;
    }

    private async Task AddBreaksAsync(ScheduleSession session, IEnumerable<BreakTimes> breaks)
    {
        foreach (var times in breaks.Distinct())
        {
            await _breaks.InsertAsync(new ScheduleBreak
            {
                TenantId = session.TenantId, OwnerDoctorId = session.OwnerDoctorId, ScheduleSessionId = session.Id,
                StartTime = times.StartTime, EndTime = times.EndTime
            });
        }
    }

    private async Task AddServicesAsync(ScheduleSession session, IEnumerable<int> serviceIds)
    {
        foreach (var serviceId in serviceIds)
        {
            await _sessionServices.InsertAsync(new SessionService
            {
                TenantId = session.TenantId, OwnerDoctorId = session.OwnerDoctorId, ScheduleSessionId = session.Id,
                ServiceId = serviceId
            });
        }
    }

    private async Task CheckBranchAsync(int doctorId, int branchId)
    {
        if (await _branches.CountAsync(b => b.Id == branchId && b.OwnerDoctorId == doctorId) == 0)
        {
            throw new EntityNotFoundException(typeof(Branch), branchId);
        }
    }

    private async Task CheckServicesAsync(int doctorId, IReadOnlyCollection<int> serviceIds)
    {
        var wanted = serviceIds.Distinct().ToList();
        var found = await _services.GetAll()
            .Where(s => s.OwnerDoctorId == doctorId && wanted.Contains(s.Id))
            .Select(s => s.Id)
            .ToListAsync();
        if (found.Count != wanted.Count)
        {
            throw new EntityNotFoundException(typeof(Service), wanted.Except(found).First());
        }
    }

    /// <exception cref="UserFriendlyException">There is an error.</exception>
    public void Check(ScheduleError? error)
    {
        if (error == null)
        {
            return;
        }

        throw new UserFriendlyException(error switch
        {
            ScheduleError.EqualTimes => L("ScheduleEqualTimes"),
            ScheduleError.SlotMinutesOutOfRange =>
                L("ScheduleSlotMinutesOutOfRange", ScheduleSession.MinSlotMinutes, ScheduleSession.MaxSlotMinutes),
            ScheduleError.CapacityRequired => L("ScheduleCapacityRequired"),
            ScheduleError.CapacityNotAllowed => L("ScheduleCapacityNotAllowed"),
            ScheduleError.ReservedPlacesOutOfRange => L("ScheduleReservedPlacesOutOfRange"),
            ScheduleError.InvalidDateRange => L("ScheduleInvalidDateRange"),
            ScheduleError.DayNotInDateRange => L("ScheduleDayNotInDateRange"),
            ScheduleError.BreakOutsideSession => L("ScheduleBreakOutsideSession"),
            ScheduleError.IncompleteTimes => L("ScheduleIncompleteTimes"),
            ScheduleError.SettingOutOfRange => L("ScheduleSettingOutOfRange"),
            _ => throw new ArgumentOutOfRangeException(nameof(error))
        });
    }
}
