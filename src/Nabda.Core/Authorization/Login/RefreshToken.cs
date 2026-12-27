using Abp.Domain.Entities.Auditing;
using System;
using System.ComponentModel.DataAnnotations;
using Nabda.Data;

namespace Nabda.Authorization.Login;

/// <summary>
/// One refresh token of a session. A session is a family: each use replaces the token with a new one.
/// Platform data.
/// </summary>
[PlatformData]
public class RefreshToken : CreationAuditedEntity<long>
{
    public const int MaxDeviceNameLength = 128;

    public long UserId { get; set; }

    /// <summary>
    /// The clinic of the user, or null for platform users. Deliberately not IMayHaveTenant: tokens are
    /// looked up before anyone is signed in, so no tenant filter applies and every query states its own condition.
    /// </summary>
    public int? TenantId { get; set; }

    /// <summary>SHA-256 of the token. The token itself is never stored.</summary>
    [Required]
    [StringLength(SecretToken.HashLength)]
    public string TokenHash { get; set; }

    public Guid FamilyId { get; set; }

    /// <summary>The fixed end of the session. No token of the family lives longer.</summary>
    public DateTime FamilyExpiresAt { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public RefreshTokenRevokeReason? RevokeReason { get; set; }

    public long? ReplacedById { get; set; }

    [Required]
    [StringLength(SecretToken.HashLength)]
    public string SecurityStampHash { get; set; }

    public LoginClient Client { get; set; }

    public bool RememberMe { get; set; }

    [StringLength(MaxDeviceNameLength)]
    public string DeviceName { get; set; }
}
