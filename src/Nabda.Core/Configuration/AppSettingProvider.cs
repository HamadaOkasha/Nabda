using Abp.Configuration;
using System.Collections.Generic;

namespace Nabda.Configuration;

public class AppSettingProvider : SettingProvider
{
    public override IEnumerable<SettingDefinition> GetSettingDefinitions(SettingDefinitionProviderContext context)
    {
        return new[]
        {
            new SettingDefinition(AppSettingNames.UiTheme, "red", scopes: SettingScopes.Application | SettingScopes.Tenant | SettingScopes.User, clientVisibilityProvider: new VisibleSettingClientVisibilityProvider()),

            // For the whole platform, so tenants cannot raise it
            new SettingDefinition(AppSettingNames.MaxFileSizeBytes, (5 * 1024 * 1024).ToString(), scopes: SettingScopes.Application)
        };
    }
}
