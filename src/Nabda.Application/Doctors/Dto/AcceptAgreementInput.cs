using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors.Dto;

public class AcceptAgreementInput
{
    /// <summary>The version that was shown to the doctor.</summary>
    [Required]
    [StringLength(DoctorApplication.MaxAgreementVersionLength)]
    public string Version { get; set; }
}
