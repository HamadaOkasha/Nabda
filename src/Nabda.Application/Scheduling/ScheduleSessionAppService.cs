using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Linq.Extensions;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Doctors;
using Nabda.Scheduling.Dto;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Scheduling;

/// <summary>For a doctor who has not paid yet and for clinic users: <see cref="DoctorAccess"/> says who.</summary>
[AbpAuthorize]
public class ScheduleSessionAppService : NabdaAppServiceBase, IScheduleSessionAppService
{
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<ScheduleBreak> _breaks;
    private readonly IRepository<SessionService> _sessionServices;
    private readonly ScheduleManager _scheduleManager;
    private readonly DoctorAccess _doctorAccess;

    public ScheduleSessionAppService(
        IRepository<ScheduleSession> sessions,
        IRepository<ScheduleBreak> breaks,
        IRepository<SessionService> sessionServices,
        ScheduleManager scheduleManager,
        DoctorAccess doctorAccess)
    {
        _sessions = sessions;
        _breaks = breaks;
        _sessionServices = sessionServices;
        _scheduleManager = scheduleManager;
        _doctorAccess = doctorAccess;
    }

    public async Task<PagedResultDto<SessionDto>> GetAllAsync(GetSessionsDto input)
    {
        var doctorId = await CheckReadAsync();
        var query = _sessions.GetAll()
            .Where(s => s.OwnerDoctorId == doctorId)
            .WhereIf(input.BranchId != null, s => s.BranchId == input.BranchId);

        var totalCount = await query.CountAsync();
        var items = await query.OrderBy(s => s.DayOfWeek).ThenBy(s => s.StartTime).ThenBy(s => s.Id)
            .PageBy(input).ToListAsync();

        return new PagedResultDto<SessionDto>(totalCount, await ToDtosAsync(items));
    }

    public async Task<SessionDto> GetAsync(EntityDto input)
    {
        return await ToDtoAsync(await GetOwnAsync(input.Id, await CheckReadAsync()));
    }

    public async Task<SessionDto> CreateAsync(CreateSessionDto input)
    {
        var doctorId = await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Schedule);
        var session = await _scheduleManager.CreateSessionAsync(doctorId, input.BranchId, ToDetails(input));
        await CurrentUnitOfWork.SaveChangesAsync();

        return await ToDtoAsync(session);
    }

    public async Task<ChangeResult> UpdateAsync(UpdateSessionDto input)
    {
        return await _scheduleManager.UpdateSessionAsync(
            await GetForChangeAsync(input.Id), ToDetails(input), input.ConfirmedAppointmentCount);
    }

    public async Task DeleteAsync(EntityDto input)
    {
        await _scheduleManager.DeleteSessionAsync(await GetForChangeAsync(input.Id));
    }

    /// <summary>Also for the reception, to book and to move.</summary>
    private Task<int> CheckReadAsync()
    {
        return _doctorAccess.CheckAsync(
            PermissionNames.Clinic_Schedule, PermissionNames.Clinic_Appointments_View,
            PermissionNames.Clinic_Appointments_Create, PermissionNames.Clinic_Appointments_Edit);
    }

    private async Task<ScheduleSession> GetForChangeAsync(int id)
    {
        return await GetOwnAsync(id, await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Schedule));
    }

    /// <summary>Another doctor's session is not found.</summary>
    private async Task<ScheduleSession> GetOwnAsync(int id, int doctorId)
    {
        return await _sessions.FirstOrDefaultAsync(s => s.Id == id && s.OwnerDoctorId == doctorId)
            ?? throw new EntityNotFoundException(typeof(ScheduleSession), id);
    }

    private static SessionDetails ToDetails(SessionBaseDto input)
    {
        return new SessionDetails(
            input.DayOfWeek.Value, input.StartTime.Value, input.EndTime.Value, input.Mode, input.SlotMinutes,
            input.Capacity, input.ClinicReservedSlots, input.OnlineBookingEnabled.Value, input.ValidFrom.Value,
            input.ValidTo, input.Breaks.Select(b => new BreakTimes(b.StartTime.Value, b.EndTime.Value)).ToList(),
            input.ServiceIds);
    }

    private async Task<SessionDto> ToDtoAsync(ScheduleSession session)
    {
        return (await ToDtosAsync(new List<ScheduleSession> { session })).Single();
    }

    private async Task<List<SessionDto>> ToDtosAsync(List<ScheduleSession> sessions)
    {
        var ids = sessions.Select(s => s.Id).ToList();
        var breaks = (await _breaks.GetAllListAsync(b => ids.Contains(b.ScheduleSessionId)))
            .ToLookup(b => b.ScheduleSessionId);
        var services = (await _sessionServices.GetAllListAsync(l => ids.Contains(l.ScheduleSessionId)))
            .ToLookup(l => l.ScheduleSessionId, l => l.ServiceId);

        return sessions.Select(session => new SessionDto
        {
            Id = session.Id,
            BranchId = session.BranchId,
            DayOfWeek = session.DayOfWeek,
            StartTime = session.StartTime,
            EndTime = session.EndTime,
            Mode = session.Mode,
            SlotMinutes = session.SlotMinutes,
            Capacity = session.Capacity,
            ClinicReservedSlots = session.ClinicReservedSlots,
            OnlineBookingEnabled = session.OnlineBookingEnabled,
            ValidFrom = session.ValidFrom,
            ValidTo = session.ValidTo,
            Breaks = breaks[session.Id].OrderBy(b => session.GetOffsets(b).From)
                .Select(b => new BreakDto { StartTime = b.StartTime, EndTime = b.EndTime }).ToList(),
            ServiceIds = services[session.Id].OrderBy(id => id).ToList()
        }).ToList();
    }
}
