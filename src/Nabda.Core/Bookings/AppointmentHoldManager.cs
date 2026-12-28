using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using System;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>
/// The one place where a hold takes a time, keeps it longer or becomes an appointment. All of it needs a
/// <see cref="BookingContext"/>, and reads the hold again inside its transaction.
/// </summary>
public class AppointmentHoldManager : DomainService
{
    private readonly IRepository<AppointmentHold, long> _holds;
    private readonly BookedSlotGuard _guard;
    private readonly HoldTokens _tokens;
    private readonly AppointmentManager _appointments;

    public AppointmentHoldManager(
        IRepository<AppointmentHold, long> holds,
        BookedSlotGuard guard,
        HoldTokens tokens,
        AppointmentManager appointments)
    {
        _holds = holds;
        _guard = guard;
        _tokens = tokens;
        _appointments = appointments;
    }

    /// <summary>
    /// Saves a new live hold of the context's clinic, if its time is free.
    /// </summary>
    public async Task CreateAsync(BookingContext context, AppointmentHold hold)
    {
        await _guard.AcceptAsync(context, hold);

        hold.PublicId = Guid.NewGuid();
        hold.TokenHash = SecretToken.Hash(_tokens.Create(hold.PublicId));
        hold.ReleasedAt = null;
        hold.ExtendedAt = null;
        hold.AppointmentId = null;
        hold.Start(context.Now);

        await _holds.InsertAndGetIdAsync(hold);
    }

    /// <returns>False if the hold is no longer live or was extended before.</returns>
    public async Task<bool> TryExtendForReceiptAsync(BookingContext context, long holdId)
    {
        var hold = await GetAsync(context, holdId);

        return hold.TryExtendForReceipt(context.Now);
    }

    /// <returns>False if the hold is no longer live.</returns>
    public async Task<bool> TryReleaseAsync(BookingContext context, long holdId)
    {
        var hold = await GetAsync(context, holdId);

        return hold.TryRelease(context.Now);
    }

    /// <summary>
    /// Creates the appointment of a live hold, for the time and price that were held. The caller gives the rest, such as
    /// the status and the copies of the service.
    /// </summary>
    /// <returns>False, and nothing saved, if the hold is no longer live.</returns>
    public async Task<bool> TryConvertAsync(
        BookingContext context, long holdId, Appointment appointment, AppointmentActor actor)
    {
        var hold = await GetAsync(context, holdId);
        if (!hold.IsLive(context.Now))
        {
            return false;
        }

        appointment.BranchId = hold.BranchId;
        appointment.ServiceId = hold.ServiceId;
        appointment.ScheduleSessionId = hold.ScheduleSessionId;
        appointment.SessionDate = hold.SessionDate;
        appointment.LocalDate = hold.LocalDate;
        appointment.StartTime = hold.StartTime;
        appointment.EndTime = hold.EndTime;
        appointment.StartUtc = hold.StartUtc;
        appointment.EndUtc = hold.EndUtc;
        appointment.BlockedUntilUtc = hold.BlockedUntilUtc;
        appointment.UsesReservedSlot = hold.UsesReservedSlot;
        appointment.Price = hold.Price;
        appointment.DepositDue = hold.DepositDue;
        appointment.CancellationDeadlineHours = hold.CancellationDeadlineHours;
        appointment.KeepDeposit = hold.KeepDeposit;
        appointment.Requirements = hold.Requirements;
        await _appointments.CreateAsync(context, appointment, actor, null, convertedHoldId: hold.Id);

        hold.AppointmentId = appointment.Id;
        return true;
    }

    private async Task<AppointmentHold> GetAsync(BookingContext context, long holdId)
    {
        var doctorId = context.DoctorId;
        var hold = await (await _holds.GetAllAsync())
            .FirstOrDefaultAsync(h => h.Id == holdId && h.DoctorId == doctorId)
            ?? throw new EntityNotFoundException(typeof(AppointmentHold), holdId);

        context.RequireLocked(hold.SessionDate, hold.StartUtc, hold.BlockedUntilUtc);

        return hold;
    }
}
