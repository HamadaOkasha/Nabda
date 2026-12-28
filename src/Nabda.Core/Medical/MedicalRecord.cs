using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Medical;

/// <summary>
/// What the doctor knows about a patient of the clinic, apart from the visits. The text is in the versions, which are
/// only added. Change it through <see cref="MedicalRecordManager"/> only.
/// </summary>
public class MedicalRecord : AuditedEntity<long>, IClinicData
{
    public int TenantId { get; set; }

    public long TenantPatientId { get; set; }

    /// <summary>Of the version that counts.</summary>
    public int VersionNumber { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }
}

public class MedicalRecordVersion : CreationAuditedEntity<long>, IClinicData, IAppendOnly
{
    public const int MaxTextLength = 4000;

    public int TenantId { get; set; }

    public long MedicalRecordId { get; set; }

    public int VersionNumber { get; set; }

    [StringLength(MaxTextLength)]
    public string History { get; set; }

    [StringLength(MaxTextLength)]
    public string ChronicDiseases { get; set; }

    [StringLength(MaxTextLength)]
    public string Allergies { get; set; }

    [StringLength(MaxTextLength)]
    public string CurrentMedications { get; set; }

    [StringLength(MaxTextLength)]
    public string Notes { get; set; }
}
