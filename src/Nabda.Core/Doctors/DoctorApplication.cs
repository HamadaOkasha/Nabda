using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors;

public enum ApplicationStatus : byte
{
    Draft = 1,
    LicenseReview = 2,
    LicenseRejected = 3,
    Published = 4,
    PaymentUnderReview = 5,
    Provisioning = 6,
    Completed = 7
}

/// <summary>A doctor's way from registration to a clinic. Platform data: no tenant filter.</summary>
[PlatformData]
public class DoctorApplication : FullAuditedEntity
{
    public const int MaxAgreementVersionLength = 32;

    public int DoctorId { get; set; }

    /// <summary>Changed by <see cref="DoctorStatusManager"/> only.</summary>
    public ApplicationStatus Status { get; internal set; } = ApplicationStatus.Draft;

    /// <summary>The licence was accepted. What a visitor would read needs a review from then on.</summary>
    public bool IsPublished => Status != ApplicationStatus.Draft && Status != ApplicationStatus.LicenseReview &&
                               Status != ApplicationStatus.LicenseRejected;

    public int? EditionId { get; set; }

    [StringLength(MaxAgreementVersionLength)]
    public string AgreementVersion { get; set; }

    public DateTime? AgreementAcceptedAt { get; set; }

    /// <summary>Why the licence was last rejected. Cleared when the application moves on.</summary>
    [StringLength(Doctor.MaxReasonLength)]
    public string RejectReason { get; internal set; }

    public int? TenantId { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }
}
