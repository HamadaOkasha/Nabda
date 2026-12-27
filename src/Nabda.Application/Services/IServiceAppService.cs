using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Bookings;
using Nabda.Dto;
using Nabda.Services.Dto;
using System.Threading.Tasks;

namespace Nabda.Services;

public interface IServiceAppService : IApplicationService
{
    Task<PagedResultDto<ServiceDto>> GetAllAsync(PagedRequestDto input);

    Task<ServiceDto> GetAsync(EntityDto input);

    Task<ServiceDto> CreateAsync(CreateServiceDto input);

    Task<ServiceDto> UpdateAsync(UpdateServiceDto input);

    Task ActivateAsync(EntityDto input);

    Task<ChangeResult> DeactivateAsync(ConfirmChangeDto input);

    Task<ChangeResult> SetBranchesAsync(SetServiceBranchesDto input);

    Task DeleteAsync(EntityDto input);
}
