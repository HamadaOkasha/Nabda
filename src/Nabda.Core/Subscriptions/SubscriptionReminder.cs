using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;

namespace Nabda.Subscriptions;

/// <summary>Days left before the paid time ends. Ended is the day after the last paid day.</summary>
public enum SubscriptionThreshold : byte
{
    Ended = 0,
    TwoDays = 2,
    SevenDays = 7
}

/// <summary>A reminder already sent for one end date, so that each is sent once. Platform data: no tenant filter.</summary>
[PlatformData]
public class SubscriptionReminder : CreationAuditedEntity<long>
{
    public int SubscriptionId { get; set; }

    /// <summary>A renewal moves the end, and the reminders start again.</summary>
    public DateOnly PeriodEnd { get; set; }

    public SubscriptionThreshold Threshold { get; set; }
}
