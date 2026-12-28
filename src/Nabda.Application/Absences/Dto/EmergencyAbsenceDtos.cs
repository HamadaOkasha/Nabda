using Abp.Application.Services.Dto;
using Abp.Auditing;
using Nabda.Bookings;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Absences.Dto;

public class CreateEmergencyAbsenceDto
{
    public const int MaxTargets = 50;

    [Required]
    [StringLength(EmergencyClosureEvent.MaxReasonLength)]
    [DisableAuditing]
    public string Reason { get; set; }

    /// <summary>In Egypt, like the other dates and times here. Null for now.</summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>Null for the start of the day.</summary>
    public TimeOnly? FromTime { get; set; }

    [Required]
    public DateOnly? ToDate { get; set; }

    /// <summary>Null, or midnight, for the end of the day.</summary>
    public TimeOnly? ToTime { get; set; }

    /// <summary>With <see cref="ScheduleSessionIds"/> what it is about. Without any, everything.</summary>
    [MaxLength(MaxTargets)]
    public List<int> BranchIds { get; set; } = new();

    [MaxLength(MaxTargets)]
    public List<int> ScheduleSessionIds { get; set; } = new();

    /// <summary>
    /// From the first answer. Nothing is saved while it differs from the number of appointments that would lose their time.
    /// </summary>
    public int ConfirmedAppointmentCount { get; set; }
}

public class EmergencyAbsenceResultDto
{
    /// <summary>Null if nothing was saved, because the number of appointments has to be confirmed first.</summary>
    public int? Id { get; set; }

    public int AppointmentCount { get; set; }

    /// <summary>Those whose patients are in the clinic now. They are taken out of the queue.</summary>
    public int PresentCount { get; set; }
}

public class EndEmergencyAbsenceDto : EntityDto
{
    /// <summary>In Egypt. Null for now, which cancels an absence that has not begun.</summary>
    public DateOnly? ToDate { get; set; }

    /// <summary>Null for the end of the day.</summary>
    public TimeOnly? ToTime { get; set; }
}

public class EndedAbsenceDto
{
    /// <summary>How many appointments have their old time again.</summary>
    public int RestoredCount { get; set; }
}

public class EmergencyAbsenceDto : EntityDto
{
    /// <summary>In UTC, like the other moments here.</summary>
    public DateTime StartUtc { get; set; }

    public DateTime EndUtc { get; set; }

    /// <summary>As it was recorded.</summary>
    public DateTime OriginalEndUtc { get; set; }

    public bool IsCancelled { get; set; }

    public int AppointmentCount { get; set; }

    /// <summary>Those that nobody has decided about yet.</summary>
    public int OpenCount { get; set; }
}

public class EmergencyAbsenceDetailsDto : EmergencyAbsenceDto
{
    [DisableAuditing]
    public string Reason { get; set; }

    public DateTime CreationTime { get; set; }

    public string CreatorName { get; set; }

    /// <summary>When it was made shorter or cancelled.</summary>
    public DateTime? ChangedAt { get; set; }

    public string ChangedByName { get; set; }

    /// <summary>Empty, with <see cref="Sessions"/>, if it is about everything.</summary>
    public List<string> BranchNames { get; set; }

    public List<AbsenceSessionDto> Sessions { get; set; }

    public List<AbsenceAppointmentDto> Appointments { get; set; }
}

public class AbsenceSessionDto
{
    public string BranchName { get; set; }

    /// <summary>Null for a session on one date.</summary>
    public DayOfWeek? DayOfWeek { get; set; }

    public DateOnly ValidFrom { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }
}

public class AbsencePlaceDto
{
    public string BranchName { get; set; }

    public DateOnly Date { get; set; }

    /// <summary>Null without a time of its own.</summary>
    public TimeOnly? StartTime { get; set; }
}

/// <summary>What happened to one appointment, from losing its time to the decision and the refund.</summary>
public class AbsenceAppointmentDto
{
    public long AppointmentId { get; set; }

    /// <summary>Null for a user who may not see appointments.</summary>
    public string PatientName { get; set; }

    public AbsencePlaceDto Old { get; set; }

    /// <summary>When a message told the patient. Null if none has arrived at the provider.</summary>
    public DateTime? NotifiedAt { get; set; }

    /// <summary>When the clinic told them itself.</summary>
    public DateTime? ContactedAt { get; set; }

    public string ContactedByName { get; set; }

    /// <summary>The times that were suggested on the patient's page.</summary>
    public List<AbsencePlaceDto> Offers { get; set; }

    /// <summary>Null while the patient has not decided.</summary>
    public AbsenceOutcome? Outcome { get; set; }

    public DateTime? DecidedAt { get; set; }

    public AppointmentActor? DecidedBy { get; set; }

    /// <summary>Of the clinic. Null if the patient decided.</summary>
    public string DecidedByName { get; set; }

    /// <summary>Null unless it has a time again.</summary>
    public AbsencePlaceDto New { get; set; }

    /// <summary>Null for a user who may not see payments.</summary>
    public AppointmentPaymentStatus? PaymentStatus { get; set; }

    public bool OwesRefund { get; set; }
}
