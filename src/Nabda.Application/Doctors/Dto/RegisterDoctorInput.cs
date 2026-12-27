using Abp.Auditing;
using Abp.Authorization.Users;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors.Dto;

public class RegisterDoctorInput
{
    // An empty form field is no address, which [EmailAddress] would refuse
    private string _contactEmail;

    [Required]
    [StringLength(64)]
    public string Proof { get; set; }

    [Required]
    [StringLength(Doctor.MaxNameLength)]
    public string FullName { get; set; }

    [Required]
    [StringLength(AbpUserBase.MaxPlainPasswordLength)]
    [DisableAuditing]
    public string Password { get; set; }

    public int SpecialtyId { get; set; }

    [EmailAddress]
    [StringLength(Doctor.MaxEmailLength)]
    public string ContactEmail
    {
        get => _contactEmail;
        set => _contactEmail = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
