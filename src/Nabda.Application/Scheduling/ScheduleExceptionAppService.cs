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
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Scheduling;

/// <summary>For a doctor who has not paid yet and for clinic users: <see cref="DoctorAccess"/> says who.</summary>
[AbpAuthorize]
public class ScheduleExceptionAppService : NabdaAppServiceBase, IScheduleExceptionAppService
{
    private readonly IRepository<ScheduleException> _exceptions;
    private readonly ScheduleManager _scheduleManager;
    private readonly DoctorAccess _doctorAccess;

    public ScheduleExceptionAppService(
        IRepository<ScheduleException> exceptions,
        ScheduleManager scheduleManager,
        DoctorAccess doctorAccess)
    {
        _exceptions = exceptions;
        _scheduleManager = scheduleManager;
        _doctorAccess = doctorAccess;
    }

    public async Task<PagedResultDto<ScheduleExceptionDto>> GetAllAsync(GetScheduleExceptionsDto input)
    {
        var doctorId = await _doctorAccess.CheckAsync(
            PermissionNames.Clinic_Schedule, PermissionNames.Clinic_Appointments_View);
        var query = _exceptions.GetAll()
            .Where(e => e.OwnerDoctorId == doctorId)
            .WhereIf(input.From != null, e => e.ToDate >= input.From);

        var totalCount = await query.CountAsync();
        var items = await query.OrderBy(e => e.FromDate).ThenBy(e => e.Id).PageBy(input)
            .Select(e => new ScheduleExceptionDto
            {
                Id = e.Id,
                FromDate = e.FromDate,
                ToDate = e.ToDate,
                StartTime = e.StartTime,
                EndTime = e.EndTime,
                BranchId = e.BranchId,
                ScheduleSessionId = e.ScheduleSessionId,
                Type = e.Type,
                Reason = e.Reason
            })
            .ToListAsync();

        return new PagedResultDto<ScheduleExceptionDto>(totalCount, items);
    }

    public async Task<ChangeResult> CreateAsync(CreateScheduleExceptionDto input)
    {
        var doctorId = await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Schedule);

        return await _scheduleManager.CreateExceptionAsync(doctorId, new ScheduleException
        {
            FromDate = input.FromDate.Value,
            ToDate = input.ToDate.Value,
            StartTime = input.StartTime,
            EndTime = input.EndTime,
            BranchId = input.BranchId,
            ScheduleSessionId = input.ScheduleSessionId,
            Type = input.Type,
            Reason = input.Reason
        }, input.ConfirmedAppointmentCount);
    }

    public async Task DeleteAsync(EntityDto input)
    {
        var doctorId = await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Schedule);
        // Another doctor's leave is not found
        var exception = await _exceptions.FirstOrDefaultAsync(e => e.Id == input.Id && e.OwnerDoctorId == doctorId)
            ?? throw new EntityNotFoundException(typeof(ScheduleException), input.Id);

        await _scheduleManager.DeleteExceptionAsync(exception);
    }
}
