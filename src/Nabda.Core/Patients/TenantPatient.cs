using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using Nabda.Services;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Patients;

/// <summary>A patient of one clinic.</summary>
public class TenantPatient : AuditedEntity<long>, IClinicData
{
    public const int MaxAdminNotesLength = 1000;
    public const int MaxAddressLength = 300;
    public const int MaxOtherPhoneLength = 20;

    public int TenantId { get; set; }

    public long PatientId { get; set; }

    /// <summary>Counts from 1 in each clinic.</summary>
    public int PatientNumber { get; set; }

    /// <summary>
    /// As this clinic knows them. Another spelling, from <see cref="Patient"/>, would tell that they have been in another
    /// clinic.
    /// </summary>
    [Required]
    [StringLength(Patient.MaxNameLength)]
    public string FullName { get; set; }

    [Required]
    [StringLength(Patient.MaxNameLength)]
    public string NormalizedName { get; set; }

    /// <summary>For the reception. Never medical.</summary>
    [StringLength(MaxAdminNotesLength)]
    public string AdminNotes { get; set; }

    /// <summary>
    /// This and what follows is only what this clinic was told. Copied to <see cref="Patient"/>, it would tell that they
    /// have been in another clinic.
    /// </summary>
    public DateOnly? DateOfBirth { get; set; }

    public Gender? Gender { get; set; }

    [StringLength(MaxAddressLength)]
    public string Address { get; set; }

    /// <summary>Of a relative, for example. No message goes there.</summary>
    [StringLength(MaxOtherPhoneLength)]
    public string OtherPhone { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }
}
