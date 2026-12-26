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

            // Each retry waits twice as long as the one before, up to the maximum.
            new SettingDefinition(AppSettingNames.OutboxMaxAttempts, "8"),
            new SettingDefinition(AppSettingNames.OutboxFirstRetryDelaySeconds, "60"),
            new SettingDefinition(AppSettingNames.OutboxMaxRetryDelaySeconds, "3600"),

            new SettingDefinition(AppSettingNames.OtpCodeMinutes, "5"),
            new SettingDefinition(AppSettingNames.OtpMaxAttempts, "5"),
            new SettingDefinition(AppSettingNames.OtpProofMinutes, "15"),
            new SettingDefinition(AppSettingNames.OtpResendSeconds, "60"),
            new SettingDefinition(AppSettingNames.OtpPerPhonePerHour, "5"),
            new SettingDefinition(AppSettingNames.OtpPerPhonePerDay, "10"),
            new SettingDefinition(AppSettingNames.OtpPerIpPerMinute, "5"),
            new SettingDefinition(AppSettingNames.OtpPerIpPerHour, "20"),
            new SettingDefinition(AppSettingNames.OtpPlatformPerHour, "300"),
            new SettingDefinition(AppSettingNames.OtpPlatformPerDay, "2000"),
            // The alert about few verified codes needs at least this many codes.
            new SettingDefinition(AppSettingNames.OtpAlertMinSample, "20"),
            new SettingDefinition(AppSettingNames.OtpAlertVerifiedPercent, "30")
        };
    }
}
