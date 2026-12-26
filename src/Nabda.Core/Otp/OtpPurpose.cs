namespace Nabda.Otp;

/// <summary>What a code is for. A code and its proof cannot be used for anything else.</summary>
public enum OtpPurpose
{
    DoctorRegistration = 1,
    Booking = 2,
    PasswordReset = 3
}
