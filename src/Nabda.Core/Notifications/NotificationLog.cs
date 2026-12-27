using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using System;
using Nabda.Data;

namespace Nabda.Notifications;

public enum NotificationStatus
{
    Sending = 0,
    Sent = 1,
    Failed = 2
}

/// <summary>
/// One notification and what became of it. Platform data: it has no data filter.
/// </summary>
[PlatformData]
public class NotificationLog : Entity<long>, IHasCreationTime
{
    public const int MaxProviderLength = 64;
    public const int MaxMaskedRecipientLength = 256;
    public const int MaxProviderMessageIdLength = 128;

    /// <summary>Null for notifications sent without the outbox, such as OTP codes.</summary>
    public long? OutboxMessageId { get; set; }

    public NotificationChannel Channel { get; set; }

    /// <summary>The clinic the message was for, or null. Not a data filter.</summary>
    public int? TenantId { get; set; }

    public string Provider { get; set; }

    /// <summary>The masked phone number, or the masked email address for email.</summary>
    public string MaskedPhone { get; set; }

    public NotificationStatus Status { get; set; }

    public string ProviderMessageId { get; set; }

    public decimal? Cost { get; set; }

    public DateTime CreationTime { get; set; }

    /// <summary>When the last send was started.</summary>
    public DateTime AttemptedAt { get; set; }

    /// <summary>Changes with every attempt, so that only one of two concurrent attempts is saved.</summary>
    public Guid AttemptId { get; set; }
}
