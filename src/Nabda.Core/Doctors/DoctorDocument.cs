using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors;

public enum DocumentType : byte
{
    GraduationCertificate = 1,
    PracticeLicense = 2,
    SyndicateCard = 3,
    SpecialtyCertificate = 4
}

public enum DocumentStatus : byte
{
    Pending = 1,
    Accepted = 2,
    Rejected = 3,
    Superseded = 4
}

/// <summary>
/// An uploaded document. A doctor has at most one pending and one accepted document of each type, so a renewal
/// leaves the old one in force until it is accepted. Platform data: no tenant filter.
/// </summary>
[PlatformData]
public class DoctorDocument : FullAuditedEntity<long>
{
    // It is copied to the doctor, so it must fit there.
    public const int MaxNumberLength = LicenseNumbers.MaxLength;

    public static bool NeedsNumberAndExpiry(DocumentType type)
    {
        return type == DocumentType.PracticeLicense || type == DocumentType.SyndicateCard;
    }

    public int DoctorId { get; set; }

    public DocumentType Type { get; set; }

    /// <summary>A stored file.</summary>
    public Guid FileId { get; set; }

    /// <summary>The number written on the document, as typed.</summary>
    [StringLength(MaxNumberLength)]
    public string Number { get; set; }

    /// <summary>The last day the document is valid, in Egypt.</summary>
    public DateOnly? ExpiryDate { get; set; }

    /// <summary>Changed by <see cref="DoctorStatusManager"/> only.</summary>
    public DocumentStatus Status { get; internal set; } = DocumentStatus.Pending;

    public long? ReviewedBy { get; internal set; }

    public DateTime? ReviewedAt { get; internal set; }

    [StringLength(Doctor.MaxReasonLength)]
    public string RejectReason { get; internal set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }
}
