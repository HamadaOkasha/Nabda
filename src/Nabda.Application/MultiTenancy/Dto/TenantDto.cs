using Abp.Application.Services.Dto;
using Abp.AutoMapper;
using Abp.MultiTenancy;
using Nabda.Localization;
using System.ComponentModel.DataAnnotations;

namespace Nabda.MultiTenancy.Dto;

[AutoMapFrom(typeof(Tenant))]
public class TenantDto : EntityDto
{
    [Required]
    [StringLength(AbpTenantBase.MaxTenancyNameLength)]
    [RegularExpression(AbpTenantBase.TenancyNameRegex,
        ErrorMessageResourceType = typeof(ValidationTexts), ErrorMessageResourceName = nameof(ValidationTexts.InvalidTenancyName))]
    public string TenancyName { get; set; }

    [Required]
    [StringLength(AbpTenantBase.MaxNameLength)]
    public string Name { get; set; }

    public bool IsActive { get; set; }
}
