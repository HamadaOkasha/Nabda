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
            new SettingDefinition(AppSettingNames.PatientSessionMaxDays, "90"),

            // Each retry waits twice as long as the one before, up to the maximum.
            new SettingDefinition(AppSettingNames.OutboxMaxAttempts, "8"),
            new SettingDefinition(AppSettingNames.OutboxFirstRetryDelaySeconds, "60"),
            new SettingDefinition(AppSettingNames.OutboxMaxRetryDelaySeconds, "3600"),

            // For the whole platform, so tenants cannot raise it
            new SettingDefinition(AppSettingNames.MaxFileSizeBytes, (5 * 1024 * 1024).ToString(), scopes: SettingScopes.Application)
        };
    }
}
