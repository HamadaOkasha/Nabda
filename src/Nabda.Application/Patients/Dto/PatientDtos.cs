using Abp.Application.Services.Dto;
using Abp.Auditing;
using Nabda.Dto;
using Nabda.Services;
using System;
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

/// <summary>What the clinic knows about a patient. Nothing medical.</summary>
public class PatientDetailsDto : UpdatePatientDto
{
    public int PatientNumber { get; set; }

    /// <summary>It belongs to the patient, who proves it: a clinic cannot change it.</summary>
    public string PhoneNumber { get; set; }

    /// <summary>In whole years, today.</summary>
    public int? Age { get; set; }
}

public class UpdatePatientDto : EntityDto<long>
{
    [Required]
    [StringLength(Patient.MaxNameLength)]
    [DisableAuditing]
    public string FullName { get; set; }

    [DisableAuditing]
    public DateOnly? DateOfBirth { get; set; }

    [EnumDataType(typeof(Gender))]
    [DisableAuditing]
    public Gender? Gender { get; set; }

    [StringLength(TenantPatient.MaxAddressLength)]
    [DisableAuditing]
    public string Address { get; set; }

    [StringLength(TenantPatient.MaxOtherPhoneLength)]
    [DisableAuditing]
    public string OtherPhone { get; set; }

    [StringLength(TenantPatient.MaxAdminNotesLength)]
    [DisableAuditing]
    public string AdminNotes { get; set; }

    /// <summary>Of the row on the screen. If it has changed since, nothing is saved.</summary>
    [Required]
    public byte[] RowVersion { get; set; }
}
