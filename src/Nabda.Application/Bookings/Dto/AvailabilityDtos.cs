using Nabda.Scheduling;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Bookings.Dto;

public class GetAvailabilityDto
{
    public int BranchId { get; set; }

    public int ServiceId { get; set; }

    [Required]
    public DateOnly? From { get; set; }

    /// <summary>At most <see cref="AvailabilityManager.MaxDays"/> dates.</summary>
    [Required]
    public DateOnly? To { get; set; }

    /// <summary>What patients can book, or what the clinic itself can.</summary>
    [EnumDataType(typeof(SlotChannel))]
    public SlotChannel Channel { get; set; }

    /// <summary>For a new follow-up: the visit it belongs to.</summary>
    public long? OriginalAppointmentId { get; set; }

    /// <summary>The appointment that is moved, whose own time is free for it.</summary>
    public long? MovedAppointmentId { get; set; }
}

public class AvailabilityDto
{
    /// <summary>When set, nothing can be booked, and the places only show what the schedule would offer.</summary>
    public NotBookableReason? NotBookableReason { get; set; }

    public List<SlotDto> Slots { get; set; }
}

public class SlotDto
{
    /// <summary>The Egypt date of the start time, or the session date without one.</summary>
    public DateOnly Date { get; set; }

    public int ScheduleSessionId { get; set; }

    /// <summary>The day the session starts. Send it back when booking.</summary>
    public DateOnly SessionDate { get; set; }

    /// <summary>Null for a session that is booked without times.</summary>
    public TimeOnly? StartTime { get; set; }

    public DateTime? StartUtc { get; set; }

    /// <summary>Null when the place is free.</summary>
    public SlotUnavailableReason? Reason { get; set; }
}
