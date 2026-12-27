using Nabda.Notifications;
using System;

namespace Nabda.Otp;

public enum OtpRequestStatus
{
    Sent,

    /// <summary>The code stays valid, because a message that timed out may still arrive.</summary>
    SendFailed,

    InvalidPhone,

    /// <summary>Too many codes for the phone, the client address or the platform.</summary>
    LimitReached,

    /// <summary>The code cannot be sent by SMS. The reason is not told.</summary>
    NotAllowed
}

/// <param name="Reference">Needed to verify the code. Null if no code was made.</param>
/// <param name="ResendAfterSeconds">How long to wait before asking again.</param>
/// <param name="Channel">The channel of the last send. Null if nothing was sent.</param>
/// <param name="CanSendBySms">Whether an SMS backup can be asked for later.</param>
public record OtpRequestResult(
    OtpRequestStatus Status,
    Guid? Reference = null,
    int ResendAfterSeconds = 0,
    NotificationChannel? Channel = null,
    bool CanSendBySms = false);
