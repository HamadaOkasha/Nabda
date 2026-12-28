using Abp.Application.Services.Dto;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Geography.Dto;

public class GeoUnitDto : EntityDto
{
    public int? ParentId { get; set; }

    public GeoLevel Level { get; set; }

    public string Code { get; set; }

    public string NameAr { get; set; }

    public string NameEn { get; set; }

    public bool IsActive { get; set; }
}

public class CreateGeoUnitDto
{
    [EnumDataType(typeof(GeoLevel))]
    public GeoLevel Level { get; set; }

    public int? ParentId { get; set; }

    [Required]
    [StringLength(GeoUnit.MaxNameLength)]
    public string NameAr { get; set; }

    [Required]
    [StringLength(GeoUnit.MaxNameLength)]
    public string NameEn { get; set; }
}

public class UpdateGeoUnitDto : EntityDto
{
    public int? ParentId { get; set; }

    [Required]
    [StringLength(GeoUnit.MaxNameLength)]
    public string NameAr { get; set; }

    [Required]
    [StringLength(GeoUnit.MaxNameLength)]
    public string NameEn { get; set; }
}

public class PagedGeoUnitRequestDto : PagedResultRequestDto
{
    [Range(1, NabdaConsts.MaxPageSize)]
    public override int MaxResultCount { get; set; } = DefaultMaxResultCount;

    public int? ParentId { get; set; }

    public GeoLevel? Level { get; set; }

    [StringLength(NabdaConsts.MaxKeywordLength)]
    public string Keyword { get; set; }

    public bool? IsActive { get; set; }
}

public class GetActiveChildrenInput
{
    /// <summary>Null returns the countries.</summary>
    public int? ParentId { get; set; }
}

public class PublicGeoUnitDto : EntityDto
{
    public GeoLevel Level { get; set; }

    public string NameAr { get; set; }

    public string NameEn { get; set; }
}
