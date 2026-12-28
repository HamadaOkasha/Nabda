using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Medical;

/// <summary>An analysis, X-ray or report. A removed one stays, but nobody can open its file.</summary>
public class MedicalAttachment : CreationAuditedEntity<long>, IClinicData
{
    public const int MaxTitleLength = 200;
    public const int MaxReasonLength = 500;

    /// <summary>Of one patient, without the removed ones.</summary>
    public const int MaxCount = 200;

    public int TenantId { get; set; }

    public long TenantPatientId { get; set; }

    /// <summary>Null if it belongs to no visit.</summary>
    public long? MedicalVisitId { get; set; }

    public Guid FileId { get; set; }

    [Required]
    [StringLength(MaxTitleLength)]
    public string Title { get; set; }

    public DateTime? RemovedAt { get; set; }

    public long? RemovedByUserId { get; set; }

    [StringLength(MaxReasonLength)]
    public string RemovedReason { get; set; }
}
