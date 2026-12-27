using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors.Dto;

/// <summary>What is null does not change.</summary>
public class RequestProfileChangeInput
{
    [StringLength(Doctor.MaxNameLength)]
    public string FullName { get; set; }

    public int? SpecialtyId { get; set; }

    [EnumDataType(typeof(DoctorTitle))]
    public DoctorTitle? Title { get; set; }

    [StringLength(LicenseNumbers.MaxLength)]
    public string LicenseNumber { get; set; }
}

public class ProfileChangeDto
{
    public string NewName { get; set; }

    public int? NewSpecialtyId { get; set; }

    public DoctorTitle? NewTitle { get; set; }

    public string NewLicenseNumber { get; set; }

    public ProfileChangeStatus Status { get; set; }

    public string RejectReason { get; set; }

    public DateTime CreationTime { get; set; }

    public static ProfileChangeDto From(DoctorProfileChange change)
    {
        return change == null ? null : new ProfileChangeDto
        {
            NewName = change.NewName,
            NewSpecialtyId = change.NewSpecialtyId,
            NewTitle = change.NewTitle,
            NewLicenseNumber = change.NewLicenseNumber,
            Status = change.Status,
            RejectReason = change.RejectReason,
            CreationTime = change.CreationTime
        };
    }
}
