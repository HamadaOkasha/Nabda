using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Scheduling;
using Nabda.Timing;
using Nabda.Validation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>A place, as chosen from the list of free times.</summary>
/// <param name="StartUtc">Null for a session that is booked without times, and for a walk-in.</param>
public record SlotChoice(
    int DoctorId, int BranchId, int ServiceId, int ScheduleSessionId, DateOnly SessionDate, DateTime? StartUtc);

/// <summary>A time that is kept for a patient. Whoever has the token may confirm or release it.</summary>
public record HeldSlot(
    Guid PublicId, string Token, DateTime ExpiresAt, DateOnly Date, TimeOnly? StartTime, decimal Price);

/// <summary>
/// Books a time of the current clinic, for a patient online or for its staff. Call it outside a unit of work:
/// <see cref="BookingTransaction"/> opens its own.
/// </summary>
public class BookingManager : DomainService
{
    private static readonly SlotUnavailableReason[] TakenReasons =
    {
        SlotUnavailableReason.Busy, SlotUnavailableReason.Full, SlotUnavailableReason.Reserved
    };

    private readonly BookingTransaction _transaction;
    private readonly AvailabilityManager _availability;
    private readonly BookingEligibility _eligibility;
    private readonly AppointmentManager _appointmentManager;
    private readonly AppointmentHoldManager _holdManager;
    private readonly HoldTokens _tokens;
    private readonly IRepository<AppointmentHold, long> _holds;

    public BookingManager(
        BookingTransaction transaction,
        AvailabilityManager availability,
        BookingEligibility eligibility,
        AppointmentManager appointmentManager,
        AppointmentHoldManager holdManager,
        HoldTokens tokens,
        IRepository<AppointmentHold, long> holds)
    {
        _transaction = transaction;
        _availability = availability;
        _eligibility = eligibility;
        _appointmentManager = appointmentManager;
        _holdManager = holdManager;
        _tokens = tokens;
        _holds = holds;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>Keeps a time for <see cref="AppointmentHold.Lifetime"/> while the patient confirms their phone.</summary>
    /// <param name="key">Chosen by the client for this request. Sent again, it gets the same hold.</param>
    public async Task<HeldSlot> HoldAsync(Guid key, SlotChoice choice, string phone)
    {
        if (!PhoneNumbers.TryNormalize(phone, out var normalizedPhone))
        {
            throw new UserFriendlyException(L("InvalidPhoneNumber"));
        }

        var publicId = await _transaction.RunOnceAsync(
            new IdempotentRequest("Hold", key, new { choice, normalizedPhone }),
            choice.DoctorId,
            await GetDatesAsync(choice),
            async context =>
            {
                var (slot, availability) = await RequireAsync(context, choice, SlotChannel.Online);
                var hold = new AppointmentHold { Phone = normalizedPhone, Price = availability.Service.Price };
                Fill(hold, choice, slot);
                await _holdManager.CreateAsync(context, hold);

                return hold.PublicId.ToString();
            },
            () => LooksTakenAsync(choice, SlotChannel.Online));

        var saved = await _transaction.ReadAsync(() => FindHoldAsync(Guid.Parse(publicId)));

        return new HeldSlot(
            saved.PublicId, _tokens.Create(saved.PublicId), saved.ExpiresAt, saved.LocalDate, saved.StartTime, saved.Price);
    }

    /// <summary>
    /// Turns a live hold into an appointment, at the price that was shown. It waits for the clinic's approval unless the
    /// clinic confirms by itself and the service allows it.
    /// </summary>
    /// <returns>The number of the appointment.</returns>
    public async Task<string> ConfirmHoldAsync(Guid key, Guid publicId, string token)
    {
        var held = await GetHoldAsync(publicId, token);

        return await _transaction.RunOnceAsync(
            new IdempotentRequest("ConfirmHold", key, new { publicId }),
            held.DoctorId,
            GetDates(held),
            async context =>
            {
                var hold = await FindHoldAsync(publicId);
                if (!hold.IsLive(context.Now))
                {
                    throw context.Refuse(BookingRefusal.HoldExpired);
                }

                var choice = new SlotChoice(
                    hold.DoctorId, hold.BranchId, hold.ServiceId, hold.ScheduleSessionId, hold.SessionDate, hold.StartUtc);
                var (_, availability) = await RequireAsync(context, choice, SlotChannel.Online, hold.Id);

                var confirms = availability.Request.Settings.AutoConfirm && !availability.Service.NeedsApproval;
                var appointment = NewAppointment(availability, AppointmentSource.Online,
                    confirms ? AppointmentStatus.Confirmed : AppointmentStatus.Pending);
                if (hold.StartUtc != null)
                {
                    // The held time stays, also if the service has become longer or shorter since
                    appointment.DurationMinutes = (int)(hold.EndUtc.Value - hold.StartUtc.Value).TotalMinutes;
                    appointment.BufferMinutes = (int)(hold.BlockedUntilUtc.Value - hold.EndUtc.Value).TotalMinutes;
                }

                if (!await _holdManager.TryConvertAsync(context, hold.Id, appointment, AppointmentActor.Patient))
                {
                    throw context.Refuse(BookingRefusal.HoldExpired);
                }

                return appointment.Number;
            });
    }

    /// <summary>Gives the time back. Doing it again changes nothing.</summary>
    public async Task ReleaseHoldAsync(Guid publicId, string token)
    {
        var held = await GetHoldAsync(publicId, token);

        await _transaction.RunAsync(held.DoctorId, GetDates(held),
            context => _holdManager.TryReleaseAsync(context, held.Id));
    }

    /// <summary>
    /// Books for a patient who called or came. The caller has checked the permission.
    /// </summary>
    /// <param name="isWalkIn">In the clinic now: no time, and only in a session of today.</param>
    /// <returns>The number of the appointment.</returns>
    public async Task<string> BookByClinicAsync(Guid key, SlotChoice choice, bool isWalkIn)
    {
        if (isWalkIn && choice.StartUtc != null)
        {
            throw new ArgumentException("A walk-in has no time.", nameof(choice));
        }

        return await _transaction.RunOnceAsync(
            new IdempotentRequest("ClinicBooking", key, new { choice, isWalkIn }),
            choice.DoctorId,
            await GetDatesAsync(choice),
            async context =>
            {
                var (slot, availability) = await RequireAsync(context, choice, SlotChannel.Clinic);
                CheckWithoutTime(context, choice, isWalkIn, availability);

                var appointment = NewAppointment(availability,
                    isWalkIn ? AppointmentSource.WalkIn : AppointmentSource.Reception, AppointmentStatus.Confirmed);
                appointment.Price = availability.Service.Price;
                Fill(appointment, choice, slot);
                await _appointmentManager.CreateAsync(context, appointment, AppointmentActor.Staff);

                return appointment.Number;
            },
            () => LooksTakenAsync(choice, SlotChannel.Clinic));
    }

    private static void CheckWithoutTime(
        BookingContext context, SlotChoice choice, bool isWalkIn, Availability availability)
    {
        if (choice.StartUtc != null)
        {
            return;
        }

        // Yesterday's session may still run; one that has ended was refused before
        var today = EgyptTime.Today(context.Now);
        var session = availability.Request.Sessions.Single(s => s.Id == choice.ScheduleSessionId);
        if (isWalkIn ? choice.SessionDate > today : session.Mode != ScheduleMode.DailyCapacity)
        {
            throw context.Refuse(BookingRefusal.NotAvailable);
        }
    }

    /// <summary>
    /// The place if it can be booked, from what is in the database under the locks. A hold that is being confirmed had
    /// enough notice when it was made.
    /// </summary>
    private async Task<(Slot Slot, Availability Availability)> RequireAsync(
        BookingContext context, SlotChoice choice, SlotChannel channel, long? holdId = null)
    {
        if (await _eligibility.GetReasonAsync(context.DoctorId, channel, context.Now) != null)
        {
            throw context.Refuse(BookingRefusal.NotAvailable);
        }

        var availability = await _availability.LoadAsync(ToQuery(choice, channel, context.Now, holdId));
        if (holdId != null)
        {
            availability.Request.Settings.MinNoticeMinutes = 0;
        }

        var slot = SlotCalculator.GetSlot(
            availability.Request, choice.ScheduleSessionId, choice.SessionDate, choice.StartUtc);
        if (slot?.IsAvailable != true)
        {
            throw context.Refuse(IsTaken(slot) ? BookingRefusal.SlotTaken : BookingRefusal.NotAvailable);
        }

        return (slot, availability);
    }

    /// <summary>A hint to refuse early. What is wrong in another way is told under the locks.</summary>
    private async Task<bool> LooksTakenAsync(SlotChoice choice, SlotChannel channel)
    {
        var availability = await _availability.LoadAsync(ToQuery(choice, channel, Clock.Now, null));

        return IsTaken(SlotCalculator.GetSlot(
            availability.Request, choice.ScheduleSessionId, choice.SessionDate, choice.StartUtc));
    }

    private static bool IsTaken(Slot slot)
    {
        return slot?.Reason != null && TakenReasons.Contains(slot.Reason.Value);
    }

    /// <summary>A place of the session can be on the day after it starts.</summary>
    private static AvailabilityQuery ToQuery(SlotChoice choice, SlotChannel channel, DateTime now, long? holdId)
    {
        return new AvailabilityQuery(
            choice.DoctorId, choice.BranchId, choice.ServiceId, choice.SessionDate, choice.SessionDate.AddDays(1),
            channel, now, holdId);
    }

    private async Task<IReadOnlyList<DateOnly>> GetDatesAsync(SlotChoice choice)
    {
        if (choice.SessionDate < ScheduleSession.MinDate || choice.SessionDate > ScheduleSession.MaxDate)
        {
            throw new UserFriendlyException(L("BookingNotAvailable"));
        }

        if (choice.StartUtc == null)
        {
            return BookingDates.For(choice.SessionDate, null, null);
        }

        // A start far from its session is never a place, and would lock dates without end
        var start = choice.StartUtc.Value;
        if (start.Kind != DateTimeKind.Utc ||
            Math.Abs((start - choice.SessionDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)).TotalDays) > 3)
        {
            throw new UserFriendlyException(L("BookingNotAvailable"));
        }

        var service = (await _transaction.ReadAsync(
            () => _availability.LoadAsync(ToQuery(choice, SlotChannel.Clinic, Clock.Now, null)))).Service;

        return BookingDates.For(
            choice.SessionDate, start, start.AddMinutes(service.DurationMinutes + service.BufferMinutes));
    }

    private static IReadOnlyList<DateOnly> GetDates(AppointmentHold hold)
    {
        return BookingDates.For(hold.SessionDate, hold.StartUtc, hold.BlockedUntilUtc);
    }

    /// <summary>An unknown hold and a wrong token look the same.</summary>
    private async Task<AppointmentHold> GetHoldAsync(Guid publicId, string token)
    {
        var hold = await _transaction.ReadAsync(() => FindHoldAsync(publicId));
        var isRight = hold != null && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(hold.TokenHash), Encoding.ASCII.GetBytes(SecretToken.Hash(token ?? "")));

        return isRight ? hold : throw new EntityNotFoundException(typeof(AppointmentHold), publicId);
    }

    private async Task<AppointmentHold> FindHoldAsync(Guid publicId)
    {
        return await (await _holds.GetAllAsync()).AsNoTracking().FirstOrDefaultAsync(h => h.PublicId == publicId);
    }

    /// <summary>Copies what later changes of the setup must not touch.</summary>
    private static Appointment NewAppointment(
        Availability availability, AppointmentSource source, AppointmentStatus status)
    {
        var (service, settings) = (availability.Service, availability.Request.Settings);

        return new Appointment
        {
            Source = source,
            Status = status,
            ServiceName = service.NameAr,
            DurationMinutes = service.DurationMinutes,
            BufferMinutes = service.BufferMinutes,
            CancellationDeadlineHours = settings.CancellationDeadlineHours,
            KeepDeposit = settings.KeepDepositAfterDeadline
        };
    }

    private static void Fill(BookedSlot row, SlotChoice choice, Slot slot)
    {
        row.BranchId = choice.BranchId;
        row.ServiceId = choice.ServiceId;
        row.ScheduleSessionId = slot.ScheduleSessionId;
        row.SessionDate = slot.SessionDate;
        row.LocalDate = slot.Date;
        row.StartTime = slot.StartTime;
        row.EndTime = slot.EndUtc == null ? null : TimeOnly.FromDateTime(EgyptTime.ToLocal(slot.EndUtc.Value));
        row.StartUtc = slot.StartUtc;
        row.EndUtc = slot.EndUtc;
        row.BlockedUntilUtc = slot.BlockedUntilUtc;
        row.UsesReservedSlot = slot.UsesReservedSlot;
    }
}
