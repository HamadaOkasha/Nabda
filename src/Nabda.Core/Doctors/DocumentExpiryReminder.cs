using Nabda.Data;
using Abp.Domain.Entities.Auditing;

namespace Nabda.Doctors;

/// <summary>Days left before a document expires. Expired is the day after its last valid day.</summary>
public enum ExpiryThreshold : byte
{
    Expired = 0,
    SevenDays = 7,
    ThirtyDays = 30,
    SixtyDays = 60
}

/// <summary>A reminder already sent, so that each is sent once. Platform data: no tenant filter.</summary>
[PlatformData]
public class DocumentExpiryReminder : CreationAuditedEntity<long>
{
    public long DocumentId { get; set; }

    public ExpiryThreshold Threshold { get; set; }
}
