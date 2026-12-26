using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Specialties.Dto;
using System.Threading.Tasks;

namespace Nabda.Specialties;

public interface ISpecialtyAppService : IApplicationService
{
    Task<PagedResultDto<SpecialtyDto>> GetAllAsync(PagedSpecialtyRequestDto input);

    Task<SpecialtyDto> CreateAsync(CreateSpecialtyDto input);

    Task<SpecialtyDto> UpdateAsync(UpdateSpecialtyDto input);

    Task ActivateAsync(EntityDto input);

    Task DeactivateAsync(EntityDto input);

    Task DeleteAsync(EntityDto input);

    Task<ListResultDto<PublicSpecialtyDto>> GetActiveListAsync();
}
