using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Absences;
using Nabda.Branches;
using Nabda.FollowUps;
using Nabda.Offline;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <param name="WithoutHoldId">The hold that is being confirmed, which does not stand in its own way.</param>
/// <param name="WithoutAppointmentId">
/// The one that is moved, which does not stand in its own way either. If an absence of the doctor took its time, it can go further ahead, and to times of a service
/// that is not booked online.
/// </param>
/// <param name="IgnoresAbsences">For a time whose deposit the patient may have sent already.</param>
/// <param name="At">For something that was done offline: when. Holds still count from <paramref name="Now"/>.</param>
/// <param name="OriginalAppointmentId">For a follow-up: the visit it belongs to.</param>
public record AvailabilityQuery(
    int DoctorId,
    int BranchId,
    int ServiceId,
    DateOnly From,
    DateOnly To,
    SlotChannel Channel,
    DateTime Now,
    long? WithoutHoldId = null,
    long? WithoutAppointmentId = null,
    long? OriginalAppointmentId = null,
    bool IgnoresAbsences = false,
    DateTime? At = null);

/// <summary>What <see cref="SlotCalculator"/> needs, as it is in the database now.</summary>
/// <param name="Service">For a follow-up with the price, duration and payment that the first visit gave.</param>
public record Availability(SlotRequest Request, Service Service);

/// <summary>
/// Reads what decides which times are free. The list of times and the booking itself both use it, so they cannot
/// disagree. Whether the doctor can be booked at all is for <see cref="BookingEligibility"/>.
/// </summary>
public class AvailabilityManager : DomainService
{
    public const int MaxDays = 31;

    private readonly IRepository<Branch> _branches;
    private readonly IRepository<Service> _services;
    private readonly IRepository<ServiceBranch> _serviceBranches;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<ScheduleException> _exceptions;
    private readonly IRepository<DoctorSettings> _settings;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<AppointmentHold, long> _holds;
    private readonly FollowUpManager _followUps;
    private readonly AbsenceRecords _absences;
    private readonly DeviceManager _devices;

    public AvailabilityManager(
        IRepository<Branch> branches,
        IRepository<Service> services,
        IRepository<ServiceBranch> serviceBranches,
        IRepository<ScheduleSession> sessions,
        IRepository<ScheduleException> exceptions,
        IRepository<DoctorSettings> settings,
        IRepository<Appointment, long> appointments,
        IRepository<AppointmentHold, long> holds,
        FollowUpManager followUps,
        AbsenceRecords absences,
        DeviceManager devices)
    {
        _branches = branches;
        _services = services;
        _serviceBranches = serviceBranches;
        _sessions = sessions;
        _exceptions = exceptions;
        _settings = settings;
        _appointments = appointments;
        _holds = holds;
        _followUps = followUps;
        _absences = absences;
        _devices = devices;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>All places of these dates, also those that cannot be booked, with the reason.</summary>
    /// <exception cref="EntityNotFoundException">The branch or service is not this doctor's.</exception>
    public async Task<IReadOnlyList<Slot>> GetAsync(AvailabilityQuery query)
    {
        if (query.From < ScheduleSession.MinDate || query.To > ScheduleSession.MaxDate || query.To < query.From ||
            query.To.DayNumber - query.From.DayNumber >= MaxDays)
        {
            throw new UserFriendlyException(L("AvailabilityDatesInvalid", MaxDays));
        }

        return SlotCalculator.GetSlots((await LoadAsync(query)).Request, query.From, query.To);
    }

    /// <summary>The same number of queries for any number of days. Nothing is tracked.</summary>
    /// <exception cref="EntityNotFoundException">The branch or service is not this doctor's.</exception>
    public async Task<Availability> LoadAsync(AvailabilityQuery query)
    {
        var doctorId = query.DoctorId;
        var branch = await (await _branches.GetAllAsync()).AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == query.BranchId && b.OwnerDoctorId == doctorId)
            ?? throw new EntityNotFoundException(typeof(Branch), query.BranchId);
        var service = await (await _services.GetAllAsync()).AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == query.ServiceId && s.OwnerDoctorId == doctorId)
            ?? throw new EntityNotFoundException(typeof(Service), query.ServiceId);
        var branchIds = await (await _serviceBranches.GetAllAsync())
            .Where(l => l.ServiceId == service.Id)
            .Select(l => l.BranchId)
            .ToListAsync();
        FollowUpTerms terms = null;
        if (query.OriginalAppointmentId != null)
        {
            terms = await _followUps.FindTermsAsync(query.OriginalAppointmentId.Value);
            if (terms?.Entitlement.ServiceId != service.Id)
            {
                throw new EntityNotFoundException(typeof(Appointment), query.OriginalAppointmentId);
            }

            terms.ApplyTo(service);
            branchIds = terms.BranchIds.ToList();
        }

        // A session of the day before can run into the first date
        var (from, to) = (query.From.AddDays(-1), query.To.AddDays(1));
        var sessions = await (await _sessions.GetAllAsync()).AsNoTracking()
            .Include(s => s.Breaks)
            .Include(s => s.Services)
            .Where(s => s.OwnerDoctorId == doctorId && s.BranchId == branch.Id)
            .Where(s => s.ValidFrom <= to && (s.ValidTo == null || s.ValidTo >= from))
            .AsSplitQuery()
            .ToListAsync();

        // Leave with times of the neighbouring days can reach into a session
        var (leaveFrom, leaveTo) = (from.AddDays(-1), to.AddDays(1));
        var exceptions = await (await _exceptions.GetAllAsync()).AsNoTracking()
            .Where(e => e.OwnerDoctorId == doctorId && e.FromDate <= leaveTo && e.ToDate >= leaveFrom)
            .ToListAsync();

        if (branch.TenantId == null)
        {
            // Before payment there are no settings and no bookings
            return new Availability(ToRequest(query, branch, service, branchIds, sessions, exceptions), service);
        }

        var settings = await (await _settings.GetAllAsync()).AsNoTracking().FirstOrDefaultAsync() ?? new DoctorSettings();
        var maxDaysAhead = settings.MaxDaysAhead;
        if (terms != null)
        {
            var daysLeft = terms.ValidUntil.DayNumber - EgyptTime.Today(query.At ?? query.Now).DayNumber;
            // The clinic may move one that is booked to a later day: the doctor can be away until the right ends
            settings.MaxDaysAhead = query.Channel == SlotChannel.Clinic && query.WithoutAppointmentId != null
                ? Math.Max(settings.MaxDaysAhead, daysLeft)
                : daysLeft;
        }

        // Not when a paid booking is completed: the money has been sent
        if (query.Channel == SlotChannel.Online && query.WithoutAppointmentId == null && !query.IgnoresAbsences)
        {
            service.BookingEnabled = service.IsBookedOnline;
        }

        var absenceEnd = query.WithoutAppointmentId == null
            ? null
            : await _absences.FindOpenEndAsync(query.WithoutAppointmentId.Value);
        if (absenceEnd != null)
        {
            var today = EgyptTime.Today(query.Now);
            settings.MaxDaysAhead = Math.Max(settings.MaxDaysAhead, maxDaysAhead) +
                                    Math.Max(0, EgyptTime.Today(absenceEnd.Value).DayNumber - today.DayNumber);
            service.BookingEnabled = true;
        }

        var absences = query.IgnoresAbsences
            ? new List<AbsencePeriod>()
            : (await _absences.GetPeriodsAsync(
                EgyptTime.ToUtcBoundary(from.ToDateTime(TimeOnly.MinValue)),
                EgyptTime.ToUtcBoundary(to.AddDays(1).ToDateTime(TimeOnly.MinValue)))).Values.ToList();

        return new Availability(ToRequest(query, branch, service, branchIds, sessions, exceptions) with
        {
            Settings = settings,
            Absences = absences,
            Bookings = await GetBookingsAsync(query),
            // What was done offline comes when the devices are in contact again
            PlacesHeldBy = query.Channel == SlotChannel.Clinic && query.At == null
                ? await _devices.FindHolderOfPlacesAsync(branch.Id, query.Now)
                : null
        }, service);
    }

    /// <summary>In all branches: the doctor is in one place at a time.</summary>
    private async Task<List<SlotBooking>> GetBookingsAsync(AvailabilityQuery query)
    {
        // Everything whose time can touch these dates: a session starts at most a day before its last place, and a
        // booking blocks less than a day
        var doctorId = query.DoctorId;
        var (from, to) = (query.From.AddDays(-2), query.To.AddDays(2));

        var appointments = await (await _appointments.GetAllAsync()).AsNoTracking()
            .Where(Appointment.TakesTime)
            .Where(a => a.DoctorId == doctorId && a.SessionDate >= from && a.SessionDate <= to)
            .Where(a => a.Id != query.WithoutAppointmentId)
            .ToListAsync();
        var holds = await (await _holds.GetAllAsync()).AsNoTracking()
            .Where(AppointmentHold.LiveAt(query.Now))
            .Where(h => h.DoctorId == doctorId && h.SessionDate >= from && h.SessionDate <= to)
            .Where(h => h.Id != query.WithoutHoldId)
            .ToListAsync();

        return appointments.Concat<BookedSlot>(holds).Select(b => b.ToSlotBooking()).ToList();
    }

    private static SlotRequest ToRequest(
        AvailabilityQuery query,
        Branch branch,
        Service service,
        List<int> branchIds,
        List<ScheduleSession> sessions,
        List<ScheduleException> exceptions)
    {
        return new SlotRequest
        {
            Branch = new SlotBranch(branch.Id, branch.IsActive, branch.IsPublished),
            Service = new SlotService(
                service.Id, service.DurationMinutes, service.BufferMinutes, service.IsActive, service.BookingEnabled, branchIds),
            Sessions = sessions,
            Exceptions = exceptions,
            NowUtc = query.At ?? query.Now,
            Channel = query.Channel
        };
    }
}
