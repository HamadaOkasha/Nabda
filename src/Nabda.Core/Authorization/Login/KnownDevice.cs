using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Authorization.Login;

/// <summary>
/// A browser that has signed in to an account before, recognised by a secret in a cookie. It grants no access:
/// it only gives the account's owner a failure count of their own, so that strangers cannot lock them out.
/// Platform data.
/// </summary>
[PlatformData]
public class KnownDevice : Entity<long>, IHasCreationTime
{
    public long UserId { get; set; }

    /// <summary>SHA-256 of the cookie. The cookie itself is never stored.</summary>
    [Required]
    [StringLength(SecretToken.HashLength)]
    public string TokenHash { get; set; }

    /// <summary>A password change gives the account a new stamp, and so forgets the device.</summary>
    [Required]
    [StringLength(SecretToken.HashLength)]
    public string SecurityStampHash { get; set; }

    public DateTime CreationTime { get; set; }

    public DateTime ExpiresAt { get; set; }

    /// <summary>Wrong passwords since the last login. At the limit of a lockout the device is forgotten.</summary>
    public int FailedCount { get; set; }
}
