using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Patients;

public enum ConsentChannel : byte
{
    /// <summary>Ticked by the patient, whose phone was proven with a code.</summary>
    Code = 1,

    /// <summary>A form signed at the clinic.</summary>
    Paper = 2
}

/// <summary>
/// The proof that a patient agreed, one for each booking they agreed in. It names no clinic: the platform must not tell
/// which doctor a patient sees. So it does not say which user added it either.
/// </summary>
[PlatformData]
public class PatientConsent : Entity<long>, IHasCreationTime
{
    public const int MaxVersionLength = 32;

    public DateTime CreationTime { get; set; }

    public long PatientId { get; set; }

    /// <summary>Which <see cref="ConsentText"/> they read.</summary>
    [Required]
    [StringLength(MaxVersionLength)]
    public string TextVersion { get; set; }

    public ConsentChannel Channel { get; set; }

    [Required]
    [StringLength(Patient.MaxPhoneLength)]
    public string Phone { get; set; }

    public DateTime? WithdrawnAt { get; set; }
}
