using Abp.Domain.Entities.Auditing;
using System.ComponentModel.DataAnnotations;
using Nabda.Data;

namespace Nabda.Geography;

/// <summary>The six levels of spec 8. The level of a unit never changes.</summary>
public enum GeoLevel
{
    Country = 1,
    Governorate = 2,
    Markaz = 3,
    City = 4,
    Village = 5,
    Area = 6
}

/// <summary>A geographic unit of any level. Platform data: no tenant.</summary>
[PlatformData]
public class GeoUnit : FullAuditedEntity
{
    public const int MaxNameLength = 128;

    public const int MaxCodeLength = 32;

    public int? ParentId { get; set; }

    public virtual GeoUnit Parent { get; set; }

    public GeoLevel Level { get; set; }

    /// <summary>The stable code of an imported unit. Null for a unit added by an admin.</summary>
    [StringLength(MaxCodeLength)]
    public string Code { get; set; }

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

    /// <summary>
    /// Whether a unit of this level may be placed under a unit of the parent level (null for no parent).
    /// Villages belong to a markaz, not to its city. A parent is always of a higher level, so there are no cycles.
    /// </summary>
    public static bool IsValidParent(GeoLevel level, GeoLevel? parentLevel)
    {
        return level switch
        {
            GeoLevel.Country => parentLevel == null,
            GeoLevel.Governorate => parentLevel == GeoLevel.Country,
            GeoLevel.Markaz => parentLevel == GeoLevel.Governorate,
            GeoLevel.City or GeoLevel.Village => parentLevel == GeoLevel.Markaz,
            GeoLevel.Area => parentLevel is GeoLevel.City or GeoLevel.Village,
            _ => false
        };
    }
}
