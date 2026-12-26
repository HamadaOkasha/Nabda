namespace Nabda.Configuration;

public static class AppSettingNames
{
    public const string UiTheme = "App.UiTheme";

    // How long logins last. Host settings.
    public const string PortalSessionHours = "App.Login.PortalSessionHours";
    public const string PortalRememberedIdleDays = "App.Login.PortalRememberedIdleDays";
    public const string PortalRememberedMaxDays = "App.Login.PortalRememberedMaxDays";
    public const string PatientSessionIdleDays = "App.Login.PatientSessionIdleDays";
    public const string PatientSessionMaxDays = "App.Login.PatientSessionMaxDays";

    public const string OutboxMaxAttempts = "App.Outbox.MaxAttempts";
    public const string OutboxFirstRetryDelaySeconds = "App.Outbox.FirstRetryDelaySeconds";
    public const string OutboxMaxRetryDelaySeconds = "App.Outbox.MaxRetryDelaySeconds";

    public const string MaxFileSizeBytes = "App.Files.MaxSizeBytes";
}
