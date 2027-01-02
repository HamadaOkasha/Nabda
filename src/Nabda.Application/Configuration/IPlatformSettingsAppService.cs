using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Configuration.Dto;
using System.Threading.Tasks;

namespace Nabda.Configuration;

public interface IPlatformSettingsAppService : IApplicationService
{
    Task<ListResultDto<PlatformSettingDto>> GetAsync();

    Task UpdateAsync(UpdatePlatformSettingsInput input);

    Task<ContactLinksDto> GetContactLinksAsync();

    /// <summary>All of them together: what is empty is not shown any more.</summary>
    Task UpdateContactLinksAsync(ContactLinksDto input);
}
