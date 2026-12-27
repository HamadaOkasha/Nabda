using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Bookings;
using Nabda.Scheduling.Dto;
using System.Threading.Tasks;

namespace Nabda.Scheduling;

/// <summary>Leave and closures. To change one, delete it and create another.</summary>
public interface IScheduleExceptionAppService : IApplicationService
{
    Task<PagedResultDto<ScheduleExceptionDto>> GetAllAsync(GetScheduleExceptionsDto input);

    Task<ChangeResult> CreateAsync(CreateScheduleExceptionDto input);

    Task DeleteAsync(EntityDto input);
}
