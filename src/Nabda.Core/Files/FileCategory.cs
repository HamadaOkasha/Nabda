namespace Nabda.Files;

/// <summary>Stored as a number, so existing values must not change.</summary>
public enum FileCategory : byte
{
    DoctorDocument = 1,
    ProfileImage = 2,
    PlatformReceipt = 3,
    ClinicReceipt = 4,
    MedicalAttachment = 5
}
