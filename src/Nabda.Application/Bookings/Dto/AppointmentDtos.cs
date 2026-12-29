using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization.Users;
using Nabda.Dto;
using Nabda.Patients;
using Nabda.Services;
using Nabda.Services.Dto;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Bookings.Dto;

public class GetAppointmentsDto : PagedRequestDto, IValidatableObject
{
    public const int MaxDays = 92;

    /// <summary>Not needed for the appointments of one patient.</summary>
    public DateOnly? From { get; set; }

    /// <summary>At most <see cref="MaxDays"/> days after <see cref="From"/>.</summary>
    public DateOnly? To { get; set; }

    public int? BranchId { get; set; }

    [EnumDataType(typeof(AppointmentStatus))]
    public AppointmentStatus? Status { get; set; }

    public long? PatientId { get; set; }

    /// <summary>
    /// A part of the patient's name or the whole number of the appointment, and for a user who may see patients also
    /// their whole mobile number.
    /// </summary>
    [StringLength(Patient.MaxNameLength)]
    [DisableAuditing] // A name or a phone number
    public string Keyword { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var isPeriod = From != null && To != null && From <= To && To.Value.DayNumber - From.Value.DayNumber <= MaxDays;
        if (!isPeriod && (PatientId == null || From != null || To != null))
        {
            yield return new ValidationResult(
                $"From and To must span at most {MaxDays} days.", new[] { nameof(From), nameof(To) });
        }
    }
}

public class SetContactedDto : EntityDto<long>
{
    public bool IsContacted { get; set; }
}

public class AppointmentDto : EntityDto<long>
{
    public string Number { get; set; }

    public AppointmentStatus Status { get; set; }

    public AppointmentSource Source { get; set; }

    public AppointmentType Type { get; set; }

    /// <summary>The visit that a follow-up belongs to.</summary>
    public long? OriginalAppointmentId { get; set; }

    public long PatientId { get; set; }

    public string PatientName { get; set; }

    /// <summary>Null for a user who may not see patients.</summary>
    public string PatientPhone { get; set; }

    public int BranchId { get; set; }

    /// <summary>Null if the branch was deleted since.</summary>
    public string BranchName { get; set; }

    public int ServiceId { get; set; }

    public string ServiceName { get; set; }

    /// <summary>With what was added since it was booked.</summary>
    public decimal Price { get; set; }

    /// <summary>Null for a user who may not see payments.</summary>
    public AppointmentPaymentStatus? PaymentStatus { get; set; }

    /// <summary>When the patient was told that the doctor will be away.</summary>
    public DateTime? ContactedAt { get; set; }

    /// <summary>The Egypt date of the start, or the session date without one.</summary>
    public DateOnly Date { get; set; }

    public TimeOnly? StartTime { get; set; }

    public TimeOnly? EndTime { get; set; }

    public int ScheduleSessionId { get; set; }

    public DateOnly SessionDate { get; set; }

    public int RescheduleCount { get; set; }
}

public class AppointmentDetailsDto : AppointmentDto
{
    public List<AppointmentChangeDto> History { get; set; }

    /// <summary>What the procedure asked when it was booked. Null for none.</summary>
    public ProcedureRequirementDto Requirements { get; set; }

    /// <summary>As they said. Null if it was not asked.</summary>
    public int? PatientAge { get; set; }

    public Gender? PatientGender { get; set; }
}

public class AppointmentChangeDto
{
    public DateTime Time { get; set; }

    public AppointmentAction Action { get; set; }

    public AppointmentActor ActorType { get; set; }

    public AppointmentStatus? FromStatus { get; set; }

    public AppointmentStatus ToStatus { get; set; }

    public DateTime? OldStart { get; set; }

    public DateTime? NewStart { get; set; }

    public string Reason { get; set; }
}

/// <summary>What the patient has to agree to before the reception may save anything about them.</summary>
public class PatientConsentDto
{
    public string Version { get; set; }

    public string Text { get; set; }
}

/// <summary>What the clinic says to book for a patient.</summary>
public class AppointmentRequestDto
{
    public int BranchId { get; set; }

    public int ServiceId { get; set; }

    public int ScheduleSessionId { get; set; }

    [Required]
    public DateOnly? SessionDate { get; set; }

    /// <summary>As in the list of free times. Null for a walk-in and in a session without times.</summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>The patient is here without an appointment.</summary>
    public bool IsWalkIn { get; set; }

    [Required]
    [StringLength(Patient.MaxNameLength)]
    [DisableAuditing] // The patient has records of their own
    public string FullName { get; set; }

    [Required]
    [StringLength(AbpUserBase.MaxPhoneNumberLength)]
    [DisableAuditing]
    public string PhoneNumber { get; set; }

    /// <summary>Required for a procedure that is not for every age.</summary>
    [Range(0, ProcedureRequirement.MaxPatientAge)]
    [DisableAuditing]
    public int? Age { get; set; }

    /// <summary>Required for a procedure for men or for women only.</summary>
    [EnumDataType(typeof(Gender))]
    [DisableAuditing]
    public Gender? Gender { get; set; }

    /// <summary>Must be true for a procedure that needs a referral.</summary>
    [DisableAuditing]
    public bool HasReferral { get; set; }

    /// <summary>Of the text that the patient agreed to, from <c>GetConsent</c>.</summary>
    [Required]
    [StringLength(PatientConsent.MaxVersionLength)]
    public string ConsentVersion { get; set; }

    /// <summary>For the messages to the patient.</summary>
    [Required]
    [StringLength(2)]
    [RegularExpression("^(ar|en)$")]
    public string Language { get; set; } = "ar";
}

public class CreateAppointmentDto : AppointmentRequestDto
{
    /// <summary>A new one for each booking. A request that is sent again with its key books once.</summary>
    [Required]
    public Guid? Key { get; set; }
}

public class CancelAppointmentDto : EntityDto<long>
{
    /// <summary>The patient asked for it. Otherwise the clinic cancels on them.</summary>
    public bool IsForPatient { get; set; }

    [Required]
    [StringLength(AppointmentStatusHistory.MaxReasonLength)]
    [DisableAuditing] // It is in the history
    public string Reason { get; set; }
}

public class RescheduleAppointmentDto : EntityDto<long>
{
    /// <summary>A new one for each change, as in <see cref="CreateAppointmentDto.Key"/>.</summary>
    [Required]
    public Guid? Key { get; set; }

    public int BranchId { get; set; }

    public int ScheduleSessionId { get; set; }

    [Required]
    public DateOnly? SessionDate { get; set; }

    public DateTime? StartUtc { get; set; }
}
