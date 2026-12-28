using Abp.Application.Services.Dto;
using Nabda.Dto;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Medical.Dto;

public class MedicalRecordTextDto
{
    [StringLength(MedicalRecordVersion.MaxTextLength)]
    public string History { get; set; }

    [StringLength(MedicalRecordVersion.MaxTextLength)]
    public string ChronicDiseases { get; set; }

    [StringLength(MedicalRecordVersion.MaxTextLength)]
    public string Allergies { get; set; }

    [StringLength(MedicalRecordVersion.MaxTextLength)]
    public string CurrentMedications { get; set; }

    [StringLength(MedicalRecordVersion.MaxTextLength)]
    public string Notes { get; set; }
}

public class MedicalRecordDto : MedicalRecordTextDto
{
    /// <summary>0 if nothing has been written yet. Send it back when saving.</summary>
    public int VersionNumber { get; set; }

    /// <summary>In UTC.</summary>
    public DateTime? ChangedAt { get; set; }
}

public class SaveMedicalRecordInput : MedicalRecordTextDto
{
    [Range(1, long.MaxValue)]
    public long PatientId { get; set; }

    /// <summary>The version on the screen. If another one counts by now, nothing is saved.</summary>
    [Range(0, int.MaxValue)]
    public int VersionNumber { get; set; }
}

public class MedicalRecordVersionDto : MedicalRecordTextDto
{
    public int VersionNumber { get; set; }

    /// <summary>In UTC.</summary>
    public DateTime Time { get; set; }

    public string UserName { get; set; }
}

public class SavedVersionDto : EntityDto<long>
{
    public int VersionNumber { get; set; }
}

public class MedicineDto
{
    [Required]
    [StringLength(Medicine.MaxNameLength)]
    public string Name { get; set; }

    /// <summary>How much, how often and for how long.</summary>
    [StringLength(Medicine.MaxInstructionsLength)]
    public string Instructions { get; set; }
}

public class MedicalVisitTextDto
{
    [StringLength(MedicalVisitVersion.MaxComplaintLength)]
    public string Complaint { get; set; }

    [StringLength(MedicalVisitVersion.MaxTextLength)]
    public string Diagnosis { get; set; }

    [StringLength(MedicalVisitVersion.MaxTextLength)]
    public string Notes { get; set; }

    [StringLength(MedicalVisitVersion.MaxTextLength)]
    public string Treatment { get; set; }

    [MaxLength(MedicalVisitVersion.MaxMedicines)]
    public List<MedicineDto> Medicines { get; set; }

    [StringLength(MedicalVisitVersion.MaxTextLength)]
    public string Recommendations { get; set; }

    public DateOnly? RecommendedFollowUpDate { get; set; }
}

public class SaveMedicalVisitInput : MedicalVisitTextDto
{
    [Range(1, long.MaxValue)]
    public long AppointmentId { get; set; }

    /// <summary>The version on the screen, or 0. If another one counts by now, nothing is saved.</summary>
    [Range(0, int.MaxValue)]
    public int VersionNumber { get; set; }
}

public class VoidMedicalVisitInput : EntityDto<long>
{
    [Range(1, int.MaxValue)]
    public int VersionNumber { get; set; }

    [Required]
    [StringLength(MedicalVisitVersion.MaxVoidReasonLength)]
    public string Reason { get; set; }
}

public class GetMedicalVisitsInput : PagedRequestDto
{
    [Range(1, long.MaxValue)]
    public long PatientId { get; set; }
}

public class MedicalVisitDto : MedicalVisitTextDto
{
    public long Id { get; set; }

    public long AppointmentId { get; set; }

    public DateOnly Date { get; set; }

    /// <summary>Null if it has been deleted.</summary>
    public string BranchName { get; set; }

    public string ServiceName { get; set; }

    public int VersionNumber { get; set; }

    public bool IsVoided { get; set; }

    public string VoidReason { get; set; }
}

/// <summary>What the doctor needs on the screen to write about one appointment.</summary>
public class AppointmentVisitDto
{
    public long PatientId { get; set; }

    public string PatientName { get; set; }

    public int? PatientAge { get; set; }

    public string Allergies { get; set; }

    public string ChronicDiseases { get; set; }

    public string CurrentMedications { get; set; }

    /// <summary>False before the patient is with the doctor, or if the plan or the clinic's state does not allow it.</summary>
    public bool CanWrite { get; set; }

    /// <summary>The last day that can be advised for a follow-up.</summary>
    public DateOnly LastFollowUpDate { get; set; }

    /// <summary>Empty, with version 0, if nothing has been written yet.</summary>
    public MedicalVisitDto Visit { get; set; }
}

public class MedicalVisitVersionDto : MedicalVisitTextDto
{
    public int VersionNumber { get; set; }

    /// <summary>In UTC.</summary>
    public DateTime Time { get; set; }

    public string UserName { get; set; }

    public bool IsVoided { get; set; }

    public string VoidReason { get; set; }
}

public class MedicalAttachmentDto : EntityDto<long>
{
    public Guid FileId { get; set; }

    public string Title { get; set; }

    /// <summary>In UTC.</summary>
    public DateTime CreationTime { get; set; }

    /// <summary>The day of the visit it belongs to, if any.</summary>
    public DateOnly? VisitDate { get; set; }
}

public class DiscardMedicalAttachmentInput : EntityDto<long>
{
    [Required]
    [StringLength(MedicalAttachment.MaxReasonLength)]
    public string Reason { get; set; }
}
