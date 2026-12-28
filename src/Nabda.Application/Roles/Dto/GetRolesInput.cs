using Abp.Authorization;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Roles.Dto;

public class GetRolesInput
{
    [StringLength(PermissionSetting.MaxNameLength)]
    public string Permission { get; set; }
}
