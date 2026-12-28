namespace Nabda.Features;

public static class NabdaFeatures
{
    /// <summary>How many branches of a clinic may be active.</summary>
    public const string MaxBranches = "Nabda.MaxBranches";

    /// <summary>How many receptionists of a clinic may be active.</summary>
    public const string MaxReceptionists = "Nabda.MaxReceptionists";

    /// <summary>How many messages a month a plan includes. After them, only reminders stop.</summary>
    public const string MaxMonthlyMessages = "Nabda.MaxMonthlyMessages";

    /// <summary>Whether the doctor can write medical records. What was written can always be read.</summary>
    public const string MedicalRecords = "Nabda.MedicalRecords";

    /// <summary>Whether files can be added to them.</summary>
    public const string MedicalAttachments = "Nabda.MedicalAttachments";

    /// <summary>Whether new visits give a right to follow-ups. What was given before stays.</summary>
    public const string FollowUps = "Nabda.FollowUps";
}
