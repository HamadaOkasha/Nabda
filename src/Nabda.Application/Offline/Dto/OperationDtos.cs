using Abp.Auditing;
using Nabda.Bookings.Dto;
using Nabda.Medical.Dto;
using Nabda.Queue;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Offline.Dto;

/// <summary>One thing that was done offline.</summary>
public class OfflineOperationDto
{
    /// <summary>Chosen by the device. An operation that is sent again with its ID is not done again.</summary>
    public Guid Id { get; set; }

    /// <summary>Counts up on the device.</summary>
    [Range(1, int.MaxValue)]
    public int Sequence { get; set; }

    [EnumDataType(typeof(OfflineOperationType))]
    public OfflineOperationType Type { get; set; }

    /// <summary>In UTC, by the clock of the server as the device knows it.</summary>
    public DateTime ExecutedAt { get; set; }

    public long? AppointmentId { get; set; }

    /// <summary>Instead of the appointment, for one that was booked offline: the ID of that operation.</summary>
    public Guid? BookingOperationId { get; set; }

    /// <summary>To check in and to start a visit: the session that the patient came to, and the day it starts.</summary>
    public int? ScheduleSessionId { get; set; }

    public DateOnly? SessionDate { get; set; }

    /// <summary>To check in: the number that the patient got, without the F.</summary>
    public int? QueueNumber { get; set; }

    /// <summary>Why someone is urgent. Null to take the mark away.</summary>
    [StringLength(QueueEntry.MaxUrgentReasonLength)]
    public string UrgentReason { get; set; }

    /// <summary>Of a payment in cash.</summary>
    [Range(0.01, 1_000_000)]
    public decimal? Amount { get; set; }

    public AppointmentRequestDto Booking { get; set; }

    public OfflineVisitDto Visit { get; set; }
}

public class OfflineVisitDto : MedicalVisitTextDto
{
    /// <summary>The version that the doctor had on the screen, counting what was written offline.</summary>
    [Range(0, int.MaxValue)]
    public int VersionNumber { get; set; }
}

public class PushOperationsDto : DeviceProofDto
{
    public const int MaxOperations = 25;

    /// <summary>
    /// Each one is an <see cref="OfflineOperationDto"/> in JSON, in the order of its sequence. As text, so that one the
    /// server cannot read does not hold up the others.
    /// </summary>
    [Required]
    [MaxLength(MaxOperations)]
    [DisableAuditing]
    public List<string> Operations { get; set; }
}

public class OperationResultDto
{
    public Guid Id { get; set; }

    /// <summary>Null to try again later. The operations after it were not looked at.</summary>
    public SyncResult? Result { get; set; }

    public SyncReason Reason { get; set; }

    /// <summary>In the language of the user, if a rule of the clinic refused it.</summary>
    public string Message { get; set; }

    /// <summary>For a booking: the new appointment.</summary>
    public long? AppointmentId { get; set; }
}

public class PushResultDto
{
    public List<OperationResultDto> Results { get; set; }
}
