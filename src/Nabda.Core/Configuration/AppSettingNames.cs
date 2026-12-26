namespace Nabda.Configuration;

public static class AppSettingNames
{
    public const string UiTheme = "App.UiTheme";

    public const string OutboxMaxAttempts = "App.Outbox.MaxAttempts";
    public const string OutboxFirstRetryDelaySeconds = "App.Outbox.FirstRetryDelaySeconds";
    public const string OutboxMaxRetryDelaySeconds = "App.Outbox.MaxRetryDelaySeconds";

    public const string OtpCodeMinutes = "App.Otp.CodeMinutes";
    public const string OtpMaxAttempts = "App.Otp.MaxAttempts";
    public const string OtpProofMinutes = "App.Otp.ProofMinutes";
    public const string OtpResendSeconds = "App.Otp.ResendSeconds";
    public const string OtpPerPhonePerHour = "App.Otp.PerPhonePerHour";
    public const string OtpPerPhonePerDay = "App.Otp.PerPhonePerDay";
    public const string OtpPerIpPerMinute = "App.Otp.PerIpPerMinute";
    public const string OtpPerIpPerHour = "App.Otp.PerIpPerHour";
    public const string OtpPlatformPerHour = "App.Otp.PlatformPerHour";
    public const string OtpPlatformPerDay = "App.Otp.PlatformPerDay";
    public const string OtpAlertMinSample = "App.Otp.AlertMinSample";
    public const string OtpAlertVerifiedPercent = "App.Otp.AlertVerifiedPercent";
}
