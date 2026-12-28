using Abp.Dependency;
using Abp.Domain.Entities;
using Abp.Timing;
using Nabda.Bookings;
using Nabda.Payments;
using Nabda.PublicPages.Dto;
using Nabda.Scheduling;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.PublicPages.Guests;

/// <summary>The free times of the current clinic, for a patient who books or moves an appointment.</summary>
public class GuestTimes : ITransientDependency
{
    /// <summary>As many days with free times as fit on a phone.</summary>
    private const int DaysShown = 5;

    /// <summary>How far to look for them, in steps of <see cref="AvailabilityManager.MaxDays"/>.</summary>
    private const int MaxSteps = 3;

    private readonly BookingTransaction _transaction;
    private readonly AvailabilityManager _availability;
    private readonly ServiceDeposit _deposit;

    public GuestTimes(BookingTransaction transaction, AvailabilityManager availability, ServiceDeposit deposit)
    {
        _deposit = deposit;
        _transaction = transaction;
        _availability = availability;
    }

    /// <param name="movedAppointmentId">The appointment that moves, whose own time is free for it.</param>
    /// <param name="originalAppointmentId">For a follow-up: the visit it belongs to.</param>
    /// <exception cref="EntityNotFoundException">The branch or service is not this doctor's.</exception>
    public async Task<PublicTimesDto> GetAsync(
        int doctorId, int branchId, int serviceId, DateOnly? from, long? movedAppointmentId = null,
        long? originalAppointmentId = null)
    {
        var now = Clock.Now;
        var today = EgyptTime.Today(now);
        var start = from > today && from < today.AddYears(1) ? from.Value : today;
        var free = new List<PublicSlotDto>();

        for (var step = 0; step < MaxSteps && free.Select(s => s.Date).Distinct().Count() <= DaysShown; step++)
        {
            var query = new AvailabilityQuery(
                doctorId, branchId, serviceId, start, start.AddDays(AvailabilityManager.MaxDays - 1), SlotChannel.Online,
                now, WithoutAppointmentId: movedAppointmentId, OriginalAppointmentId: originalAppointmentId);
            var (request, slots) = await _transaction.ReadAsync(async () =>
            {
                var loaded = (await _availability.LoadAsync(query)).Request;
                return (loaded, SlotCalculator.GetSlots(loaded, query.From, query.To));
            });
            free.AddRange(slots.Where(s => s.IsAvailable).Select(s => ToDto(s, request)));
            if (slots.Any(s => s.Reason == SlotUnavailableReason.BeyondHorizon))
            {
                break;
            }

            start = query.To.AddDays(1);
        }

        var days = free.Select(s => s.Date).Distinct().OrderBy(d => d).Take(DaysShown + 1).ToList();
        DateOnly? next = days.Count > DaysShown ? days[DaysShown] : null;

        return new PublicTimesDto
        {
            Slots = free.Where(s => next == null || s.Date < next).OrderBy(s => s.Date).ThenBy(s => s.Time).ToList(),
            NextFrom = next
        };
    }

    /// <param name="ownHoldId">The visitor's, whose time is free for them.</param>
    /// <returns>Null if the time cannot be booked now.</returns>
    public async Task<PublicOfferDto> FindAsync(
        int doctorId, int branchId, int serviceId, SlotCode code, long? ownHoldId = null)
    {
        if (code == null || code.SessionDate < ScheduleSession.MinDate || code.SessionDate > ScheduleSession.MaxDate)
        {
            return null;
        }

        var availability = await _transaction.ReadAsync(() => _availability.LoadAsync(new AvailabilityQuery(
            doctorId, branchId, serviceId, code.SessionDate, code.SessionDate.AddDays(1), SlotChannel.Online, Clock.Now,
            ownHoldId)));
        var slot = SlotCalculator.GetSlot(
            availability.Request, code.ScheduleSessionId, code.SessionDate, code.StartUtc);

        if (slot?.IsAvailable != true)
        {
            return null;
        }

        return new PublicOfferDto
        {
            Slot = ToDto(slot, availability.Request),
            Price = availability.Service.Price,
            DepositDue = await _transaction.ReadAsync(() => _deposit.GetAsync(availability.Service)),
            KeepDeposit = availability.Request.Settings.KeepDepositAfterDeadline,
            CancellationDeadlineHours = availability.Request.Settings.CancellationDeadlineHours
        };
    }

    private static PublicSlotDto ToDto(Slot slot, SlotRequest request)
    {
        return new PublicSlotDto
        {
            Code = SlotCode.Of(slot).ToString(),
            Date = slot.Date,
            Time = slot.StartTime,
            SessionStart = request.Sessions.Single(s => s.Id == slot.ScheduleSessionId).StartTime
        };
    }
}
