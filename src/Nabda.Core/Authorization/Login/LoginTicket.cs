using Abp.Domain.Entities.Auditing;
using System;
using System.ComponentModel.DataAnnotations;
using Nabda.Data;

namespace Nabda.Authorization.Login;

/// <summary>
/// Lets a person whose password was verified choose one of their accounts, once.
/// Platform data: it has no TenantId because the accounts on it belong to different clinics.
/// </summary>
[PlatformData]
public class LoginTicket : CreationAuditedEntity<long>
{
    /// <summary>SHA-256 of the ticket. The ticket itself is never stored.</summary>
    [Required]
    [StringLength(SecretToken.HashLength)]
    public string TokenHash { get; set; }

    /// <summary>
    /// The allowed accounts as "userId:tenantId:securityStampHash", separated by ';'.
    /// </summary>
    [Required]
    public string AllowedAccounts { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? ConsumedAt { get; set; }

    public bool RememberMe { get; set; }

    [StringLength(RefreshToken.MaxDeviceNameLength)]
    public string DeviceName { get; set; }
}
