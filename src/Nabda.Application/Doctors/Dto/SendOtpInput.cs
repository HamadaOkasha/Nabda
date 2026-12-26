using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors.Dto;

public class SendOtpInput
{
    [Required]
    [StringLength(32)]
    public string PhoneNumber { get; set; }

    [StringLength(4096)]
    public string CaptchaToken { get; set; }
}
