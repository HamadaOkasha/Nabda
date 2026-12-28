using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Configuration.Dto;
using System.Threading.Tasks;

namespace Nabda.Configuration;

public interface IPlatformSettingsAppService : IApplicationService
{
    Task<ListResultDto<PlatformSettingDto>> GetAsync();

    Task UpdateAsync(UpdatePlatformSettingsInput input);
}
