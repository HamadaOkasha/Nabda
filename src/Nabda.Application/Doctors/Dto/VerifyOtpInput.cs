using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors.Dto;

public class VerifyOtpInput
{
    public Guid Reference { get; set; }

    [Required]
    [StringLength(32)]
    public string PhoneNumber { get; set; }

    [Required]
    [StringLength(16)]
    public string Code { get; set; }
}
