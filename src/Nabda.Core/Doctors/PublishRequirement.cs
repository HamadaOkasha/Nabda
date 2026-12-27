namespace Nabda.Doctors;

/// <summary>
/// What a doctor needs before asking to publish. The names are the codes sent to the client, and each has a text
/// "PublishRequirement_{name}". Every value is checked by <see cref="DoctorApplicationManager"/>.
/// </summary>
public enum PublishRequirement
{
    FullName = 1,
    Specialty = 2,
    PracticeLicense = 3,
    SyndicateCard = 4,
    GraduationCertificate = 5,
    DataProcessingAgreement = 6,

    /// <summary>See <see cref="IPublishedBranchCheck"/>: phase 5 connects it to the branches.</summary>
    PublishedBranch = 7
}
