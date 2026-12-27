namespace Nabda.Doctors;

/// <summary>What a doctor writes about themselves.</summary>
public class DoctorProfile
{
    public string FullName { get; set; }

    public int SpecialtyId { get; set; }

    public DoctorTitle? RequestedTitle { get; set; }

    public int? YearsOfExperience { get; set; }

    public string Qualifications { get; set; }

    public string Bio { get; set; }

    public string ContactEmail { get; set; }
}
