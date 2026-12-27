using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Subscriptions.Dto;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

public interface IPlanAppService : IApplicationService
{
    Task<ListResultDto<PlanDto>> GetAllAsync();

    Task<PlanDto> CreateAsync(SavePlanInput input);

    Task<PlanDto> UpdateAsync(SavePlanInput input);
}
