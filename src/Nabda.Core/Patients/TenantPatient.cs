using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Patients;

/// <summary>A patient of one clinic.</summary>
public class TenantPatient : AuditedEntity<long>, IClinicData
{
    public const int MaxAdminNotesLength = 1000;

    public int TenantId { get; set; }

    public long PatientId { get; set; }

    /// <summary>Counts from 1 in each clinic.</summary>
    public int PatientNumber { get; set; }

    /// <summary>For the reception. Never medical.</summary>
    [StringLength(MaxAdminNotesLength)]
    public string AdminNotes { get; set; }
}
