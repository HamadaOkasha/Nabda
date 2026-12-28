using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Nabda.Branches;
using Nabda.Scheduling;
using Nabda.Services;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>
/// What every new appointment and hold goes through before it is saved, so that no caller can forget to look for an
/// overlap. Capacity, reserved places, breaks and leave are for <see cref="SlotCalculator"/> in the work.
/// </summary>
public class BookedSlotGuard : DomainService
{
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<Service> _services;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<AppointmentHold, long> _holds;

    public BookedSlotGuard(
        IRepository<Branch> branches,
        IRepository<Service> services,
        IRepository<ScheduleSession> sessions,
        IRepository<Appointment, long> appointments,
        IRepository<AppointmentHold, long> holds)
    {
        _branches = branches;
        _services = services;
        _sessions = sessions;
        _appointments = appointments;
        _holds = holds;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// Requires a row that is new, the dates of its times to be locked and its time to be free, gives it the context's
    /// clinic and doctor, and refuses a branch, service or session that is not this doctor's. Foreign keys cannot tie
    /// the doctor to the clinic.
    /// </summary>
    /// <param name="convertedHoldId">The hold that becomes this row, whose time it takes over.</param>
    internal async Task AcceptAsync(BookingContext context, BookedSlot row, long? convertedHoldId = null)
    {
        // A row from an attempt that lost a deadlock keeps the ID it got there
        if (row.Id != 0)
        {
            throw new InvalidOperationException(
                "This row was saved before. Create it inside the work of the booking transaction, which may run again.");
        }

        context.RequireLocked(row.SessionDate, row.StartUtc, row.BlockedUntilUtc);
        await RequireFreeAsync(context, row, convertedHoldId: convertedHoldId);

        row.TenantId = context.TenantId;
        row.DoctorId = context.DoctorId;

        var doctorId = context.DoctorId;
        if (!await (await _branches.GetAllAsync()).AnyAsync(b => b.Id == row.BranchId && b.OwnerDoctorId == doctorId))
        {
            throw new EntityNotFoundException(typeof(Branch), row.BranchId);
        }

        if (!await (await _services.GetAllAsync()).AnyAsync(s => s.Id == row.ServiceId && s.OwnerDoctorId == doctorId))
        {
            throw new EntityNotFoundException(typeof(Service), row.ServiceId);
        }

        if (!await (await _sessions.GetAllAsync()).AnyAsync(s =>
                s.Id == row.ScheduleSessionId && s.OwnerDoctorId == doctorId && s.BranchId == row.BranchId))
        {
            throw new EntityNotFoundException(typeof(ScheduleSession), row.ScheduleSessionId);
        }
    }

    /// <summary>
    /// Refuses a time that overlaps, buffers included, an appointment or live hold of the doctor in any branch. A row
    /// without a time overlaps nothing.
    /// </summary>
    internal async Task RequireFreeAsync(
        BookingContext context, BookedSlot row, long? appointmentId = null, long? convertedHoldId = null)
    {
        if (await IsTakenAsync(context, row, appointmentId, convertedHoldId))
        {
            throw context.SlotTaken();
        }
    }

    /// <summary>The rule of <see cref="RequireFreeAsync"/>, for who only asks.</summary>
    internal async Task<bool> IsTakenAsync(
        BookingContext context, BookedSlot row, long? appointmentId = null, long? convertedHoldId = null)
    {
        if (row.StartUtc == null)
        {
            return false;
        }

        var doctorId = context.DoctorId;
        var (start, end) = (row.StartUtc.Value, row.BlockedUntilUtc.Value);
        // No booking blocks longer than this, which keeps the search short
        var earliest = start.AddMinutes(-(Service.MaxDurationMinutes + Service.MaxBufferMinutes));

        var taken = await (await _appointments.GetAllAsync())
            .Where(Appointment.TakesTime)
            .AnyAsync(a => a.DoctorId == doctorId && a.Id != appointmentId &&
                           a.StartUtc > earliest && a.StartUtc < end && a.BlockedUntilUtc > start);

        return taken || await (await _holds.GetAllAsync())
            .Where(AppointmentHold.LiveAt(context.Now))
            .AnyAsync(h => h.DoctorId == doctorId && h.Id != convertedHoldId &&
                           h.StartUtc > earliest && h.StartUtc < end && h.BlockedUntilUtc > start);
    }
}
