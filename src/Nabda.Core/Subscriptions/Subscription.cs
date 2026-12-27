using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Subscriptions;

/// <summary>There is no value for expired: that is a date, so it needs no job that could fail.</summary>
public enum SubscriptionState : byte
{
    /// <summary>Paid, but the time has not started: it does with the final approval of the doctor.</summary>
    PendingApproval = 1,

    Active = 2,

    Cancelled = 3
}

/// <summary>One per clinic. Platform data: no tenant filter.</summary>
[PlatformData]
public class Subscription : FullAuditedEntity
{
    public int TenantId { get; set; }

    public int PlanId { get; set; }

    public SubscriptionState State { get; set; } = SubscriptionState.PendingApproval;

    /// <summary>The first day, in Egypt, of the time paid for without a gap. Null until the final approval.</summary>
    public DateOnly? PeriodStart { get; set; }

    /// <summary>The last day, in Egypt, on which new bookings are taken. Null until the final approval.</summary>
    public DateOnly? PeriodEnd { get; set; }

    /// <summary>The day of the month on which a period starts, so that one begun on the 31st does not drift.</summary>
    public int? AnchorDay { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }

    public bool AllowsBooking(DateOnly today) => State == SubscriptionState.Active && PeriodEnd >= today;
}
