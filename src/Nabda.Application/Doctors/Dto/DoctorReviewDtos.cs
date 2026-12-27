using Abp.Application.Services.Dto;
using Abp.Auditing;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors.Dto;

public enum DoctorReviewKind : byte
{
    /// <summary>A doctor who asks to be published.</summary>
    Application = 1,

    /// <summary>A document that a published doctor renewed or added.</summary>
    Document = 2,

    /// <summary>A change of a published page.</summary>
    ProfileChange = 3
}

/// <summary>One thing that waits for a reviewer. Open it with <see cref="ApplicationId"/>.</summary>
public class DoctorReviewItemDto
{
    public DoctorReviewKind Kind { get; set; }

    public int ApplicationId { get; set; }

    public string DoctorName { get; set; }

    public DateTime WaitingSince { get; set; }
}

public class DoctorReviewDto
{
    public int ApplicationId { get; set; }

    public ApplicationStatus Status { get; set; }

    /// <summary>Send it back with the decision.</summary>
    public byte[] RowVersion { get; set; }

    public string DoctorName { get; set; }

    public string SpecialtyNameAr { get; set; }

    public string SpecialtyNameEn { get; set; }

    public DoctorTitle? RequestedTitle { get; set; }

    public DoctorTitle? ApprovedTitle { get; set; }

    public int? YearsOfExperience { get; set; }

    public string Qualifications { get; set; }

    public string Bio { get; set; }

    public string LicenseNumber { get; set; }

    public string SyndicateNumber { get; set; }

    /// <summary>Downloaded from /api/files.</summary>
    public Guid? ProfileImageId { get; set; }

    public VerificationStatus VerificationStatus { get; set; }

    public List<ReviewDocumentDto> Documents { get; set; }

    /// <summary>Null if no change waits.</summary>
    public ReviewProfileChangeDto ProfileChange { get; set; }

    /// <summary>While something is missing, the application can only be rejected.</summary>
    public List<PublishRequirementDto> MissingRequirements { get; set; }

    public List<ReviewHistoryDto> History { get; set; }
}

public class ReviewDocumentDto : DoctorDocumentDto
{
    public long Id { get; set; }

    public DateTime CreationTime { get; set; }
}

public class ReviewProfileChangeDto : ProfileChangeDto
{
    public long Id { get; set; }

    public string NewSpecialtyNameAr { get; set; }

    public string NewSpecialtyNameEn { get; set; }

    /// <summary>Send it back with the decision.</summary>
    public byte[] RowVersion { get; set; }
}

public class ReviewHistoryDto
{
    public ApplicationStatus FromStatus { get; set; }

    public ApplicationStatus ToStatus { get; set; }

    public string Reason { get; set; }

    public long? UserId { get; set; }

    public DateTime CreationTime { get; set; }
}

public class AcceptApplicationInput : EntityDto
{
    [Required]
    public byte[] RowVersion { get; set; }
}

public class AcceptReviewInput : EntityDto<long>
{
    [Required]
    public byte[] RowVersion { get; set; }
}

public class RejectReviewInput : AcceptReviewInput
{
    /// <summary>The doctor reads it.</summary>
    [Required]
    [StringLength(Doctor.MaxReasonLength)]
    [DisableAuditing] // It may quote the document
    public string Reason { get; set; }
}

public class RejectApplicationInput : AcceptApplicationInput
{
    /// <summary>The doctor reads it.</summary>
    [Required]
    [StringLength(Doctor.MaxReasonLength)]
    [DisableAuditing] // It may quote the document
    public string Reason { get; set; }

    /// <summary>The documents to upload again. Empty if only something else is wrong.</summary>
    [Required]
    [MaxLength(DoctorDocumentManager.MaxFilesPerDoctor)]
    public List<long> DocumentIds { get; set; }
}

public class RejectDocumentInput : EntityDto<long>
{
    /// <summary>The doctor reads it.</summary>
    [Required]
    [StringLength(Doctor.MaxReasonLength)]
    [DisableAuditing] // It may quote the document
    public string Reason { get; set; }
}
