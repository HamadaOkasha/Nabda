using Abp.Application.Services.Dto;
using Abp.Runtime.Validation;
using Nabda.Validation;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Roles.Dto;

public class PagedRoleResultRequestDto : PagedResultRequestDto, IShouldNormalize
{
    [StringLength(NabdaConsts.MaxKeywordLength)]
    public string Keyword { get; set; }
    [StringLength(NabdaConsts.MaxSortingLength)]
    [AllowedSorting("Name", "DisplayName")]
    public string Sorting { get; set; }

    [Range(1, NabdaConsts.MaxPageSize)]
    public override int MaxResultCount { get => base.MaxResultCount; set => base.MaxResultCount = value; }

    public void Normalize()
    {
        if (string.IsNullOrEmpty(Sorting))
        {
            Sorting = "Name,DisplayName";
        }

        Keyword = Keyword?.Trim();
    }
}

