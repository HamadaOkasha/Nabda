using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors.Dto;

public class UpdateDoctorProfileInput
{
    // An empty form field is no address, which [EmailAddress] would refuse
    private string _contactEmail;

    [Required]
    [StringLength(Doctor.MaxNameLength)]
    public string FullName { get; set; }

    public int SpecialtyId { get; set; }

    [EnumDataType(typeof(DoctorTitle))]
    public DoctorTitle? RequestedTitle { get; set; }

    [Range(0, 80)]
    public int? YearsOfExperience { get; set; }

    [StringLength(Doctor.MaxQualificationsLength)]
    public string Qualifications { get; set; }

    [StringLength(Doctor.MaxBioLength)]
    public string Bio { get; set; }

    [EmailAddress]
    [StringLength(Doctor.MaxEmailLength)]
    public string ContactEmail
    {
        get => _contactEmail;
        set => _contactEmail = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
