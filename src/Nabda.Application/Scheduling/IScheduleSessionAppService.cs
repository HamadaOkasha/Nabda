using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Bookings;
using Nabda.Scheduling.Dto;
using System.Threading.Tasks;

namespace Nabda.Scheduling;

public interface IScheduleSessionAppService : IApplicationService
{
    Task<PagedResultDto<SessionDto>> GetAllAsync(GetSessionsDto input);

    Task<SessionDto> GetAsync(EntityDto input);

    Task<SessionDto> CreateAsync(CreateSessionDto input);

    Task<ChangeResult> UpdateAsync(UpdateSessionDto input);

    Task DeleteAsync(EntityDto input);
}
