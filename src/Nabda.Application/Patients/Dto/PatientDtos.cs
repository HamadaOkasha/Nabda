using Abp.Auditing;
using Nabda.Dto;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Patients.Dto;

public class GetPatientsDto : PagedRequestDto
{
    /// <summary>A part of the name, the whole mobile number or the number of the patient.</summary>
    [StringLength(Patient.MaxNameLength)]
    [DisableAuditing] // A name or a phone number
    public string Keyword { get; set; }
}

public class PatientDto
{
    public long Id { get; set; }

    public int PatientNumber { get; set; }

    public string FullName { get; set; }

    public string PhoneNumber { get; set; }
}
