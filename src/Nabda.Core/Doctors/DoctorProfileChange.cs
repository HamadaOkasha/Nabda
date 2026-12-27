using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors;

public enum ProfileChangeStatus : byte
{
    Pending = 1,
    Accepted = 2,
    Rejected = 3
}

/// <summary>
/// A change to a published page, waiting for review. A null value means no change. A doctor has at most one
/// pending request. Platform data: no tenant filter.
/// </summary>
[PlatformData]
public class DoctorProfileChange : FullAuditedEntity<long>
{
    private string _newLicenseNumber;

    public int DoctorId { get; set; }

    [StringLength(Doctor.MaxNameLength)]
    public string NewName { get; set; }

    public int? NewSpecialtyId { get; set; }

    /// <summary>Stored as normalized by <see cref="LicenseNumbers"/>.</summary>
    [StringLength(LicenseNumbers.MaxLength)]
    public string NewLicenseNumber
    {
        get => _newLicenseNumber;
        set => _newLicenseNumber = LicenseNumbers.Normalize(value);
    }

    public DoctorTitle? NewTitle { get; set; }

    public ProfileChangeStatus Status { get; set; } = ProfileChangeStatus.Pending;

    public long? ReviewedBy { get; set; }

    public DateTime? ReviewedAt { get; set; }

    [StringLength(Doctor.MaxReasonLength)]
    public string RejectReason { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }
}
