using Abp.Application.Services.Dto;
using Abp.Runtime.Validation;
using Nabda.Validation;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Users.Dto;

//custom PagedResultRequestDto
public class PagedUserResultRequestDto : PagedResultRequestDto, IShouldNormalize
{
    [StringLength(NabdaConsts.MaxKeywordLength)]
    public string Keyword { get; set; }
    public bool? IsActive { get; set; }
    public int? RoleId { get; set; }

    [StringLength(NabdaConsts.MaxSortingLength)]
    [AllowedSorting("UserName", "Name", "Surname", "EmailAddress", "IsActive")]
    public string Sorting { get; set; }

    [Range(1, NabdaConsts.MaxPageSize)]
    public override int MaxResultCount { get => base.MaxResultCount; set => base.MaxResultCount = value; }

    public void Normalize()
    {
        if (string.IsNullOrEmpty(Sorting))
        {
            Sorting = "UserName,EmailAddress";
        }

        Keyword = Keyword?.Trim();
    }
}
