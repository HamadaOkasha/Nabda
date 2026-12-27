using System;
using System.Collections.Generic;

namespace Nabda.Doctors.Dto;

public class DoctorApplicationDto
{
    public string FullName { get; set; }

    public int SpecialtyId { get; set; }

    public DoctorTitle? RequestedTitle { get; set; }

    public int? YearsOfExperience { get; set; }

    public string Qualifications { get; set; }

    public string Bio { get; set; }

    public string ContactEmail { get; set; }

    /// <summary>The last request to change a published page. Null if there was none.</summary>
    public ProfileChangeDto LastProfileChange { get; set; }

    /// <summary>Downloaded from /api/files.</summary>
    public Guid? ProfileImageId { get; set; }

    public ApplicationStatus Status { get; set; }

    public string RejectReason { get; set; }

    public string AgreementVersion { get; set; }

    public DateTime? AgreementAcceptedAt { get; set; }

    public List<DoctorDocumentDto> Documents { get; set; }

    /// <summary>What is still needed to ask for publishing.</summary>
    public List<PublishRequirementDto> MissingRequirements { get; set; }
}
