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

    public const string OtpCodeMinutes = "App.Otp.CodeMinutes";
    public const string OtpMaxAttempts = "App.Otp.MaxAttempts";
    public const string OtpProofMinutes = "App.Otp.ProofMinutes";
    public const string OtpResendSeconds = "App.Otp.ResendSeconds";
    public const string OtpPerPhonePerHour = "App.Otp.PerPhonePerHour";
    public const string OtpPerPhonePerDay = "App.Otp.PerPhonePerDay";
    public const string OtpPerIpPerMinute = "App.Otp.PerIpPerMinute";
    public const string OtpPerIpPerHour = "App.Otp.PerIpPerHour";
    public const string OtpPerNetworkPerHour = "App.Otp.PerNetworkPerHour";
    public const string OtpPlatformPerHour = "App.Otp.PlatformPerHour";
    public const string OtpPlatformPerDay = "App.Otp.PlatformPerDay";
    public const string OtpAlertMinSample = "App.Otp.AlertMinSample";
    public const string OtpAlertVerifiedPercent = "App.Otp.AlertVerifiedPercent";

    // Against bookings nobody comes to. They count what a phone number has booked online.
    public const string BookingMaxHoldsPerPhone = "App.Booking.MaxHoldsPerPhone";
    public const string BookingMaxUpcomingPerPhone = "App.Booking.MaxUpcomingPerPhone";
    public const string BookingMaxPerDoctorAndDay = "App.Booking.MaxPerDoctorAndDay";
    public const string BookingNoShowsBeforeApproval = "App.Booking.NoShowsBeforeApproval";
    public const string BookingNoShowDays = "App.Booking.NoShowDays";
    public const string BookingReminderHours = "App.Booking.ReminderHours";

    // A list of fewer doctors is left out of search engines, which treat such pages as thin
    public const string PublicMinDoctorsToIndex = "App.PublicPages.MinDoctorsToIndex";

    // Where doctors transfer the price of a plan to. Empty until the platform's staff write it.
    public const string PaymentInstructionsAr = "App.PlatformPayments.InstructionsAr";
    public const string PaymentInstructionsEn = "App.PlatformPayments.InstructionsEn";

    // In the footer of the public site. An empty one is not shown. ContactLinks says what they may hold
    public const string ContactPhone = "App.Contact.Phone";
    public const string ContactWhatsApp = "App.Contact.WhatsApp";
    public const string ContactFacebook = "App.Contact.Facebook";
    public const string ContactInstagram = "App.Contact.Instagram";
    public const string ContactTikTok = "App.Contact.TikTok";
    public const string ContactYouTube = "App.Contact.YouTube";
}
