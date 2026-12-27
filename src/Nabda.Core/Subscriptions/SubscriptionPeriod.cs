using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;

namespace Nabda.Subscriptions;

/// <summary>The time that one payment bought. Platform data, append only.</summary>
[PlatformData]
public class SubscriptionPeriod : CreationAuditedEntity<long>, IAppendOnly
{
    public int SubscriptionId { get; set; }

    public long PaymentId { get; set; }

    public int PlanId { get; set; }

    public DateOnly StartDate { get; set; }

    /// <summary>The last day.</summary>
    public DateOnly EndDate { get; set; }
}
