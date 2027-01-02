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
            new SettingDefinition(AppSettingNames.MaxFileSizeBytes, (5 * 1024 * 1024).ToString(), scopes: SettingScopes.Application),

            new SettingDefinition(AppSettingNames.OtpCodeMinutes, "5"),
            new SettingDefinition(AppSettingNames.OtpMaxAttempts, "5"),
            new SettingDefinition(AppSettingNames.OtpProofMinutes, "15"),
            new SettingDefinition(AppSettingNames.OtpResendSeconds, "60"),
            new SettingDefinition(AppSettingNames.OtpPerPhonePerHour, "5"),
            new SettingDefinition(AppSettingNames.OtpPerPhonePerDay, "10"),
            new SettingDefinition(AppSettingNames.OtpPerIpPerMinute, "5"),
            new SettingDefinition(AppSettingNames.OtpPerIpPerHour, "20"),
            // An IPv6 /48, where one client can hold many of the addresses above
            new SettingDefinition(AppSettingNames.OtpPerNetworkPerHour, "100"),
            new SettingDefinition(AppSettingNames.OtpPlatformPerHour, "300"),
            new SettingDefinition(AppSettingNames.OtpPlatformPerDay, "2000"),
            // The alert about few verified codes needs at least this many codes.
            new SettingDefinition(AppSettingNames.OtpAlertMinSample, "20"),
            new SettingDefinition(AppSettingNames.OtpAlertVerifiedPercent, "30"),
            new SettingDefinition(AppSettingNames.BookingMaxHoldsPerPhone, "2"),
            new SettingDefinition(AppSettingNames.BookingMaxUpcomingPerPhone, "2"),
            new SettingDefinition(AppSettingNames.BookingMaxPerDoctorAndDay, "1"),
            new SettingDefinition(AppSettingNames.BookingNoShowsBeforeApproval, "3"),
            new SettingDefinition(AppSettingNames.BookingNoShowDays, "90"),
            new SettingDefinition(AppSettingNames.BookingReminderHours, "24"),
            new SettingDefinition(AppSettingNames.PublicMinDoctorsToIndex, "3", scopes: SettingScopes.Application),
            new SettingDefinition(AppSettingNames.PaymentInstructionsAr, "", scopes: SettingScopes.Application),
            new SettingDefinition(AppSettingNames.PaymentInstructionsEn, "", scopes: SettingScopes.Application),
            new SettingDefinition(AppSettingNames.ContactPhone, "", scopes: SettingScopes.Application),
            new SettingDefinition(AppSettingNames.ContactWhatsApp, "", scopes: SettingScopes.Application),
            new SettingDefinition(AppSettingNames.ContactFacebook, "", scopes: SettingScopes.Application),
            new SettingDefinition(AppSettingNames.ContactInstagram, "", scopes: SettingScopes.Application),
            new SettingDefinition(AppSettingNames.ContactTikTok, "", scopes: SettingScopes.Application),
            new SettingDefinition(AppSettingNames.ContactYouTube, "", scopes: SettingScopes.Application)
        };
    }
}
