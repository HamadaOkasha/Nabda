using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Geography.Dto;
using System.Threading.Tasks;

namespace Nabda.Geography;

public interface IGeoUnitAppService : IApplicationService
{
    Task<PagedResultDto<GeoUnitDto>> GetAllAsync(PagedGeoUnitRequestDto input);

    Task<GeoUnitDto> CreateAsync(CreateGeoUnitDto input);

    Task<GeoUnitDto> UpdateAsync(UpdateGeoUnitDto input);

    Task ActivateAsync(EntityDto input);

    Task DeactivateAsync(EntityDto input);

    Task DeleteAsync(EntityDto input);

    Task<ListResultDto<PublicGeoUnitDto>> GetActiveChildrenAsync(GetActiveChildrenInput input);

    Task<ListResultDto<PublicGeoUnitDto>> GetActivePathAsync(EntityDto input);
}
