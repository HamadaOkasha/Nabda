using Abp.Domain.Entities;
using System;
using Nabda.Data;

namespace Nabda.Outbox;

/// <summary>
/// Work to do after a transaction commits, such as sending a message. Platform data: it has no data filter.
/// </summary>
[PlatformData]
public class OutboxMessage : Entity<long>
{
    public const int MaxEventTypeLength = 128;
    public const int MaxLastErrorLength = 500;

    public int? TenantId { get; set; }

    public string EventType { get; set; }

    /// <summary>IDs only, never names, phone numbers or message texts.</summary>
    public string PayloadJson { get; set; }

    public DateTime NextAttemptAt { get; set; }

    /// <summary>How many times a handler run has been started.</summary>
    public int Attempts { get; set; }

    public DateTime? LockedUntil { get; set; }

    /// <summary>Identifies the claim that holds the message until <see cref="LockedUntil"/>.</summary>
    public Guid? ClaimId { get; set; }

    public DateTime? ProcessedAt { get; set; }

    /// <summary>Set when the last attempt has failed. The message is not retried again.</summary>
    public DateTime? FailedAt { get; set; }

    public string LastError { get; set; }
}
