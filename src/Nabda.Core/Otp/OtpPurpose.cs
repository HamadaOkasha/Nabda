namespace Nabda.Otp;

/// <summary>What a code is for. A code and its proof cannot be used for anything else.</summary>
public enum OtpPurpose
{
    DoctorRegistration = 1,
    Booking = 2,
    /// <summary>A new password for a doctor, receptionist or applicant.</summary>
    PasswordReset = 3,

    /// <summary>
    /// The password of a patient, also the first one of a new account. It is apart from the others with the same phone.
    /// </summary>
    PatientPasswordReset = 4,

    /// <summary>To see, cancel or move an appointment without an account.</summary>
    BookingAccess = 5
}
