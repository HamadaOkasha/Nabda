using Abp.Domain.Entities.Auditing;
using System.ComponentModel.DataAnnotations;
using Nabda.Data;

namespace Nabda.Specialties;

/// <summary>Platform data: no tenant.</summary>
[PlatformData]
public class Specialty : FullAuditedEntity
{
    public const int MaxNameLength = 128;

    [Required]
    [StringLength(MaxNameLength)]
    public string NameAr { get; set; }

    [Required]
    [StringLength(MaxNameLength)]
    public string NameEn { get; set; }

    /// <summary><see cref="NameAr"/> as normalized by <see cref="Text.ArabicText"/>.</summary>
    [Required]
    [StringLength(MaxNameLength)]
    public string NormalizedName { get; set; }

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }
}
