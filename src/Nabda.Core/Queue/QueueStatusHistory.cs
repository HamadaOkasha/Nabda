using Abp.Domain.Entities.Auditing;
using Nabda.Data;

namespace Nabda.Queue;

/// <summary>One change of a <see cref="QueueEntry"/>, never edited.</summary>
public class QueueStatusHistory : CreationAuditedEntity<long>, IClinicData
{
    public int TenantId { get; set; }

    public long QueueEntryId { get; set; }

    /// <summary>Null when the patient came.</summary>
    public QueueStatus? FromStatus { get; set; }

    public QueueStatus ToStatus { get; set; }
}
