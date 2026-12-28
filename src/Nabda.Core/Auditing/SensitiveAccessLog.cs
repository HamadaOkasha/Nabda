using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using Abp.Timing;
using System;
using System.ComponentModel.DataAnnotations;
using Nabda.Data;

namespace Nabda.Auditing;

/// <summary>
/// Who looked at documents and patient data. Platform data, append only.
/// </summary>
[PlatformData]
public class SensitiveAccessLog : Entity<long>, IHasCreationTime, IAppendOnly
{
    public const string Download = "Download";
    public const string View = "View";
    public const string Update = "Update";

    public const int MaxEntityTypeLength = 64;
    public const int MaxEntityIdLength = 64;
    public const int MaxActionLength = 32;

    public long UserId { get; set; }

    /// <summary>The tenant of the user, null for the host.</summary>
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
