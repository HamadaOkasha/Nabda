using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using Abp.MultiTenancy;
using Abp.Timing;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Auditing;

/// <summary>
/// Who looked at documents and patient data. Platform data, append only:
/// NabdaDbContext refuses to update or delete a row.
/// </summary>
[MultiTenancySide(MultiTenancySides.Host)] // Also for tenants that have their own database
public class SensitiveAccessLog : Entity<long>, IHasCreationTime
{
    public const string Download = "Download";

    public const int MaxEntityTypeLength = 64;
    public const int MaxEntityIdLength = 64;
    public const int MaxActionLength = 32;

    public long UserId { get; set; }

    /// <summary>
    /// The tenant of the user, null for the host. User ids repeat between tenant databases, so both are needed.
    /// </summary>
    public int? TenantId { get; set; }

    [Required]
    [StringLength(MaxEntityTypeLength)]
    public string EntityType { get; set; }

    [Required]
    [StringLength(MaxEntityIdLength)]
    public string EntityId { get; set; }

    [Required]
    [StringLength(MaxActionLength)]
    public string Action { get; set; }

    public DateTime CreationTime { get; set; } = Clock.Now;
}
