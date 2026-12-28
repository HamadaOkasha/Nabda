using Abp.Auditing;
using Abp.Authorization.Users;
using Abp.AutoMapper;
using Abp.MultiTenancy;
using Nabda.Localization;
using System.ComponentModel.DataAnnotations;

namespace Nabda.MultiTenancy.Dto;

[AutoMapTo(typeof(Tenant))]
public class CreateTenantDto
{
    [Required]
    [StringLength(AbpTenantBase.MaxTenancyNameLength)]
    [RegularExpression(AbpTenantBase.TenancyNameRegex,
        ErrorMessageResourceType = typeof(ValidationTexts), ErrorMessageResourceName = nameof(ValidationTexts.InvalidTenancyName))]
    public string TenancyName { get; set; }

    [Required]
    [StringLength(AbpTenantBase.MaxNameLength)]
    public string Name { get; set; }

    [Required]
    [EmailAddress]
    [StringLength(AbpUserBase.MaxEmailAddressLength)]
    public string AdminEmailAddress { get; set; }

    /// <summary>The admin signs in with it.</summary>
    [Required]
    [StringLength(AbpUserBase.MaxPhoneNumberLength)]
    [DisableAuditing]
    public string AdminPhoneNumber { get; set; }

    [Required]
    [StringLength(AbpUserBase.MaxPlainPasswordLength)]
    [DisableAuditing]
    public string AdminPassword { get; set; }

    public bool IsActive { get; set; }
}
