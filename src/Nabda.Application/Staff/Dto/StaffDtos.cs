using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization.Users;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Staff.Dto;

public class StaffDto : EntityDto<long>
{
    public string Name { get; set; }

    public string PhoneNumber { get; set; }

    public bool IsActive { get; set; }

    /// <summary>After too many wrong passwords.</summary>
    public bool IsLocked { get; set; }

    public List<string> Permissions { get; set; }
}

public class StaffListDto
{
    public List<StaffDto> Items { get; set; }

    /// <summary>How many may be active in the clinic's plan.</summary>
    public int MaxActive { get; set; }

    /// <summary>What can be given to a receptionist.</summary>
    public IReadOnlyList<string> GrantablePermissions { get; set; }
}

public class UpdateStaffInput : EntityDto<long>
{
    [Required]
    [StringLength(AbpUserBase.MaxNameLength)]
    public string Name { get; set; }

    /// <summary>All that the receptionist has from now on.</summary>
    [Required]
    public List<string> Permissions { get; set; }
}

public class CreateStaffInput
{
    [Required]
    [StringLength(AbpUserBase.MaxNameLength)]
    public string Name { get; set; }

    [Required]
    [StringLength(AbpUserBase.MaxPhoneNumberLength)]
    [DisableAuditing]
    public string PhoneNumber { get; set; }

    [Required]
    [StringLength(AbpUserBase.MaxPlainPasswordLength)]
    [DisableAuditing]
    public string Password { get; set; }

    [Required]
    public List<string> Permissions { get; set; }
}

public class SetStaffPasswordInput : EntityDto<long>
{
    [Required]
    [StringLength(AbpUserBase.MaxPlainPasswordLength)]
    [DisableAuditing]
    public string NewPassword { get; set; }
}
