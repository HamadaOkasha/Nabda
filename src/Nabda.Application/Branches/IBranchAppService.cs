using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Bookings;
using Nabda.Branches.Dto;
using Nabda.Dto;
using System.Threading.Tasks;

namespace Nabda.Branches;

public interface IBranchAppService : IApplicationService
{
    Task<PagedResultDto<BranchDto>> GetAllAsync(PagedRequestDto input);

    Task<BranchDto> GetAsync(EntityDto input);

    Task<BranchDto> CreateAsync(CreateBranchDto input);

    Task<BranchDto> UpdateAsync(UpdateBranchDto input);

    Task PublishAsync(EntityDto input);

    Task<ChangeResult> UnpublishAsync(ConfirmChangeDto input);

    Task<ChangeResult> PauseAsync(ConfirmChangeDto input);

    Task ResumeAsync(EntityDto input);

    Task DeleteAsync(EntityDto input);
}
