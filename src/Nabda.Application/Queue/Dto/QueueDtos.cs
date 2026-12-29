using Abp.Application.Services.Dto;
using Abp.Auditing;
using Nabda.Bookings;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Queue.Dto;

public class GetDailyQueueDto
{
    /// <summary>
    /// The day the sessions start. If it is not given: today, with the sessions of yesterday that run past midnight or
    /// still have patients.
    /// </summary>
    public DateOnly? Date { get; set; }

    public int? BranchId { get; set; }
}

public class DailyQueueDto
{
    /// <summary>The day asked for, or today.</summary>
    public DateOnly Date { get; set; }

    public List<QueueSessionDto> Sessions { get; set; }

    /// <summary>
    /// The one patient who is being seen now, in any session and day: nobody else can start before they finish.
    /// </summary>
    public OpenConsultationDto OpenConsultation { get; set; }
}

public class OpenConsultationDto : EntityDto<long>
{
    public DateOnly Date { get; set; }

    public int ScheduleSessionId { get; set; }

    public string QueueNumber { get; set; }
}

public class QueueSessionDto
{
    public int ScheduleSessionId { get; set; }

    /// <summary>The day the session starts. Send it back with the ID.</summary>
    public DateOnly Date { get; set; }

    public int BranchId { get; set; }

    public string BranchName { get; set; }

    public TimeOnly StartTime { get; set; }

    /// <summary>Not after the start means the next day.</summary>
    public TimeOnly EndTime { get; set; }

    /// <summary>
    /// In the order for the screen: being seen, called, waiting (the next one first), expected, and then those who are
    /// done, went away or did not come.
    /// </summary>
    public List<QueueItemDto> Patients { get; set; }
}

public class QueueItemDto
{
    public long AppointmentId { get; set; }

    public string AppointmentNumber { get; set; }

    public AppointmentStatus AppointmentStatus { get; set; }

    public AppointmentSource Source { get; set; }

    public AppointmentType Type { get; set; }

    public string PatientName { get; set; }

    public string ServiceName { get; set; }

    public TimeOnly? StartTime { get; set; }

    /// <summary>Null, like everything below, until the patient comes.</summary>
    public long? EntryId { get; set; }

    /// <summary>With an F in front if a device gave it without internet.</summary>
    public string QueueNumber { get; set; }

    public QueueStatus? Status { get; set; }

    public DateTime? CheckInTime { get; set; }

    public DateTime? CalledTime { get; set; }

    public DateTime? VisitStartTime { get; set; }

    /// <summary>Null if they left without a visit.</summary>
    public DateTime? VisitEndTime { get; set; }

    public bool IsUrgent { get; set; }

    public string UrgentReason { get; set; }

    public int SkipCount { get; set; }
}

public class QueueSessionInput
{
    public int ScheduleSessionId { get; set; }

    [Required]
    public DateOnly? Date { get; set; }
}

public class MarkUrgentDto : EntityDto<long>
{
    [Required]
    [StringLength(QueueEntry.MaxUrgentReasonLength)]
    [DisableAuditing] // About the patient's health
    public string Reason { get; set; }
}

public class CallResultDto
{
    /// <summary>Null if nobody is waiting.</summary>
    public long? EntryId { get; set; }
}

public class CloseSessionResultDto
{
    public int Missed { get; set; }

    public int Left { get; set; }

    public int Unanswered { get; set; }
}
