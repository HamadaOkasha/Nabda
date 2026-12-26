using Abp.Auditing;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Users.Dto;

public class ResetPasswordDto
{
    [Required]
    [DisableAuditing]
    public string AdminPassword { get; set; }

    [Required]
    public long UserId { get; set; }

    [Required]
    [DisableAuditing]
    public string NewPassword { get; set; }
}
