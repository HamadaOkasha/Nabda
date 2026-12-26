using System;

namespace Nabda.Otp;

public enum OtpRequestStatus
{
    Sent,

    /// <summary>The code stays valid, because a message that timed out may still arrive.</summary>
    SendFailed,

    InvalidPhone,

    /// <summary>Too many codes for the phone, the client address or the platform.</summary>
    LimitReached
}

/// <param name="Reference">Needed to verify the code. Null if no code was made.</param>
/// <param name="ResendAfterSeconds">How long to wait before asking again.</param>
public record OtpRequestResult(OtpRequestStatus Status, Guid? Reference = null, int ResendAfterSeconds = 0);
