using Abp.Authorization;
using Abp.Runtime.Session;
using Nabda.Configuration.Dto;
using System.Threading.Tasks;

namespace Nabda.Configuration;

[AbpAuthorize]
public class ConfigurationAppService : NabdaAppServiceBase, IConfigurationAppService
{
    public async Task ChangeUiTheme(ChangeUiThemeInput input)
    {
        await SettingManager.ChangeSettingForUserAsync(AbpSession.ToUserIdentifier(), AppSettingNames.UiTheme, input.Theme);
    }
}
