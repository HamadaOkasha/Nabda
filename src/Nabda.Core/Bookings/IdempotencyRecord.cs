using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Bookings;

/// <summary>
/// The result of a request that must happen once. It is saved in the same transaction as the result; a request that
/// failed is not recorded and can be sent again.
/// </summary>
[PlatformData]
public class IdempotencyRecord : CreationAuditedEntity<long>
{
    public const int MaxScopeLength = 64;
    public const int MaxResultLength = 128;
    public const int HashLength = 32;

    /// <summary>Clinic plus operation.</summary>
    [Required]
    [StringLength(MaxScopeLength)]
    public string Scope { get; set; }

    /// <summary>Chosen by the client.</summary>
    public Guid Key { get; set; }

    [Required]
    [MaxLength(HashLength)]
    public byte[] RequestHash { get; set; }

    [Required]
    [StringLength(MaxResultLength)]
    public string ResultReference { get; set; }

    /// <summary>From then on the record may be deleted. Until it is, the key stays used.</summary>
    public DateTime ExpiresAt { get; set; }
}

/// <param name="Operation">Such as "Hold". Keys of different operations do not clash.</param>
/// <param name="Body">What the client asked for. The same key with another body is refused.</param>
public record IdempotentRequest(string Operation, Guid Key, object Body);
