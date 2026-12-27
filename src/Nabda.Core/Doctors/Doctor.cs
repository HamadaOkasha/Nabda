using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors;

public enum AccountStatus : byte
{
    Active = 1,
    Suspended = 2,
    Disabled = 3
}

public enum VerificationStatus : byte
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    RequiresUpdate = 4
}

/// <summary>A title above general practice. A doctor without one has no title.</summary>
public enum DoctorTitle : byte
{
    Specialist = 1,
    Consultant = 2
}

/// <summary>
/// Platform data: there is no tenant filter, although <see cref="TenantId"/> is set after payment.
/// </summary>
[PlatformData]
public class Doctor : FullAuditedEntity
{
    public const int MaxSlugLength = 64;
    public const int MaxNameLength = 128;
    public const int MaxQualificationsLength = 1000;
    public const int MaxBioLength = 2000;
    public const int MaxEmailLength = 256;
    public const int MaxSyndicateNumberLength = LicenseNumbers.MaxLength;
    public const int MaxReasonLength = 500;

    private string _licenseNumber;

    public long UserId { get; set; }

    public int? TenantId { get; set; }

    [Required]
    [StringLength(MaxSlugLength)]
    public string Slug { get; set; }

    [Required]
    [StringLength(MaxNameLength)]
    public string FullName { get; set; }

    /// <summary><see cref="FullName"/> as normalized by <see cref="Text.ArabicText"/>.</summary>
    [Required]
    [StringLength(MaxNameLength)]
    public string NormalizedName { get; set; }

    public int SpecialtyId { get; set; }

    public DoctorTitle? RequestedTitle { get; set; }

    public DoctorTitle? ApprovedTitle { get; set; }

    public int? YearsOfExperience { get; set; }

    [StringLength(MaxQualificationsLength)]
    public string Qualifications { get; set; }

    [StringLength(MaxBioLength)]
    public string Bio { get; set; }

    [StringLength(MaxEmailLength)]
    public string ContactEmail { get; set; }

    /// <summary>A stored file.</summary>
    public Guid? ProfileImageId { get; set; }

    /// <summary>Stored as normalized by <see cref="LicenseNumbers"/>. No two doctors share one.</summary>
    [StringLength(LicenseNumbers.MaxLength)]
    public string LicenseNumber
    {
        get => _licenseNumber;
        set => _licenseNumber = LicenseNumbers.Normalize(value);
    }

    [StringLength(MaxSyndicateNumberLength)]
    public string SyndicateNumber { get; set; }

    public AccountStatus AccountStatus { get; set; } = AccountStatus.Active;

    /// <summary>Why the account is not active. For platform staff only.</summary>
    [StringLength(MaxReasonLength)]
    public string AccountStatusReason { get; set; }

    public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.Pending;

    /// <summary>When the doctor first passed the final review.</summary>
    public DateTime? FinalApprovedAt { get; set; }

    public DateTime? HiddenAt { get; set; }

    [StringLength(MaxReasonLength)]
    public string HiddenReason { get; set; }
}
