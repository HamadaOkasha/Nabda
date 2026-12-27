using Abp.Application.Services.Dto;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Specialties.Dto;

public class SpecialtyDto : EntityDto
{
    public string NameAr { get; set; }

    public string NameEn { get; set; }

    public bool IsActive { get; set; }

    public int SortOrder { get; set; }
}

public class CreateSpecialtyDto
{
    [Required]
    [StringLength(Specialty.MaxNameLength)]
    public string NameAr { get; set; }

    [Required]
    [StringLength(Specialty.MaxNameLength)]
    public string NameEn { get; set; }

    public int SortOrder { get; set; }
}

public class UpdateSpecialtyDto : CreateSpecialtyDto, IEntityDto
{
    public int Id { get; set; }
}

public class PagedSpecialtyRequestDto : PagedResultRequestDto
{
    [Range(1, NabdaConsts.MaxPageSize)]
    public override int MaxResultCount { get; set; } = DefaultMaxResultCount;

    [StringLength(NabdaConsts.MaxKeywordLength)]
    public string Keyword { get; set; }

    public bool? IsActive { get; set; }
}

public class PublicSpecialtyDto : EntityDto
{
    public string NameAr { get; set; }

    public string NameEn { get; set; }
}
