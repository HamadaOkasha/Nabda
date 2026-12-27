using Abp.Application.Services.Dto;
using Abp.Runtime.Validation;
using Nabda.Validation;
using System.ComponentModel.DataAnnotations;

namespace Nabda.MultiTenancy.Dto;

public class PagedTenantResultRequestDto : PagedResultRequestDto, IShouldNormalize
{
    [StringLength(NabdaConsts.MaxKeywordLength)]
    public string Keyword { get; set; }
    public bool? IsActive { get; set; }

    [StringLength(NabdaConsts.MaxSortingLength)]
    [AllowedSorting("TenancyName", "Name", "IsActive")]
    public string Sorting { get; set; }

    [Range(1, NabdaConsts.MaxPageSize)]
    public override int MaxResultCount { get => base.MaxResultCount; set => base.MaxResultCount = value; }

    public void Normalize()
    {
        if (string.IsNullOrEmpty(Sorting))
        {
            Sorting = "TenancyName,Name";
        }

        Keyword = Keyword?.Trim();
    }
}

