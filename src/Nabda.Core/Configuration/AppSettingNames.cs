namespace Nabda.Configuration;

public static class AppSettingNames
{
    public const string UiTheme = "App.UiTheme";

    public const string OutboxMaxAttempts = "App.Outbox.MaxAttempts";
    public const string OutboxFirstRetryDelaySeconds = "App.Outbox.FirstRetryDelaySeconds";
    public const string OutboxMaxRetryDelaySeconds = "App.Outbox.MaxRetryDelaySeconds";
}
