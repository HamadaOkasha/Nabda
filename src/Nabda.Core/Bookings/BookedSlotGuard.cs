using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Nabda.Branches;
using Nabda.Scheduling;
using Nabda.Services;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>What every new appointment and hold goes through before it is saved.</summary>
public class BookedSlotGuard : DomainService
{
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<Service> _services;
    private readonly IRepository<ScheduleSession> _sessions;

    public BookedSlotGuard(
        IRepository<Branch> branches,
        IRepository<Service> services,
        IRepository<ScheduleSession> sessions)
    {
        _branches = branches;
        _services = services;
        _sessions = sessions;
    }

    /// <summary>
    /// Requires the dates of the row's times to be locked, gives the row the context's clinic and doctor, and refuses a
    /// branch, service or session that is not this doctor's. Foreign keys cannot tie the doctor to the clinic.
    /// </summary>
    public async Task AcceptAsync(BookingContext context, BookedSlot row)
    {
        context.RequireLocked(row.SessionDate, row.StartUtc, row.BlockedUntilUtc);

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
}
