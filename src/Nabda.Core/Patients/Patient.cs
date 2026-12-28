using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Patients;

/// <summary>
/// A person who has booked, once for the whole platform. The clinics see them only through their own
/// <see cref="TenantPatient"/>, so no clinic can find the patients of another.
/// </summary>
[PlatformData]
public class Patient : AuditedEntity<long>
{
    public const int MaxNameLength = 128;
    public const int MaxPhoneLength = 13;

    /// <summary>Null for a guest.</summary>
    public long? UserId { get; set; }

    [Required]
    [StringLength(MaxNameLength)]
    public string FullName { get; set; }

    [Required]
    [StringLength(MaxNameLength)]
    public string NormalizedName { get; set; }

    /// <summary>Not unique: a family can share one number, and the name tells them apart.</summary>
    [Required]
    [StringLength(MaxPhoneLength)]
    public string Phone { get; set; }

    /// <summary>When a code that was sent to the phone was last entered. Null if that never happened.</summary>
    public DateTime? PhoneVerifiedAt { get; set; }
}
