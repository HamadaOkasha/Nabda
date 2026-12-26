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
            new SettingDefinition(AppSettingNames.PortalSessionHours, "12"),
            new SettingDefinition(AppSettingNames.PortalRememberedIdleDays, "7"),
            new SettingDefinition(AppSettingNames.PortalRememberedMaxDays, "30"),
            new SettingDefinition(AppSettingNames.PatientSessionIdleDays, "30"),
            new SettingDefinition(AppSettingNames.PatientSessionMaxDays, "90")
        };
    }
}
