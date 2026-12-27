using Abp.Application.Services.Dto;
using Nabda.Dto;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Scheduling.Dto;

/// <summary>Refuses a time with seconds, which no screen shows.</summary>
public class WholeMinuteAttribute : ValidationAttribute
{
    public override bool IsValid(object value)
    {
        return value is not TimeOnly time || time.Ticks % TimeSpan.TicksPerMinute == 0;
    }
}

/// <summary>Egypt time, in whole minutes. An end before the start means the next day.</summary>
public class BreakDto
{
    [Required]
    [WholeMinute]
    public TimeOnly? StartTime { get; set; }

    [Required]
    [WholeMinute]
    public TimeOnly? EndTime { get; set; }
}

public abstract class SessionBaseDto
{
    public const int MaxBreaks = 10;
    public const int MaxServices = 100;
    public const int MaxCapacity = 1000;

    [Required]
    [EnumDataType(typeof(DayOfWeek))]
    public DayOfWeek? DayOfWeek { get; set; }

    /// <summary>Egypt time, in whole minutes.</summary>
    [Required]
    [WholeMinute]
    public TimeOnly? StartTime { get; set; }

    /// <summary>Before the start means the next day.</summary>
    [Required]
    [WholeMinute]
    public TimeOnly? EndTime { get; set; }

    [EnumDataType(typeof(ScheduleMode))]
    public ScheduleMode Mode { get; set; }

    /// <summary>Not used by <see cref="ScheduleMode.DailyCapacity"/>.</summary>
    public int SlotMinutes { get; set; }

    /// <summary>Not given for <see cref="ScheduleMode.Duration"/>.</summary>
    [Range(1, MaxCapacity)]
    public int? Capacity { get; set; }

    /// <summary>The last places, which patients cannot book online.</summary>
    public int ClinicReservedSlots { get; set; }

    /// <summary>Must be given: leaving it out would otherwise turn online booking on or off.</summary>
    [Required]
    public bool? OnlineBookingEnabled { get; set; }

    [Required]
    public DateOnly? ValidFrom { get; set; }

    /// <summary>Null means without end. The same as <see cref="ValidFrom"/> means an extra session on that date.</summary>
    public DateOnly? ValidTo { get; set; }

    [Required]
    [MaxLength(MaxBreaks)]
    public List<BreakDto> Breaks { get; set; }

    /// <summary>Empty means all services of the branch.</summary>
    [Required]
    [MaxLength(MaxServices)]
    public List<int> ServiceIds { get; set; }
}

public class SessionDto : SessionBaseDto, IEntityDto
{
    public int Id { get; set; }

    public int BranchId { get; set; }
}

public class CreateSessionDto : SessionBaseDto
{
    public int BranchId { get; set; }
}

public class UpdateSessionDto : SessionBaseDto, IEntityDto
{
    public int Id { get; set; }

    /// <summary>How many appointments the caller has seen that it affects.</summary>
    [Range(0, int.MaxValue)]
    public int ConfirmedAppointmentCount { get; set; }
}

public class GetSessionsDto : PagedRequestDto
{
    public int? BranchId { get; set; }
}

public abstract class ScheduleExceptionBaseDto
{
    [Required]
    public DateOnly? FromDate { get; set; }

    [Required]
    public DateOnly? ToDate { get; set; }

    /// <summary>Without times, the sessions that start on these dates are cancelled.</summary>
    [WholeMinute]
    public TimeOnly? StartTime { get; set; }

    [WholeMinute]
    public TimeOnly? EndTime { get; set; }

    /// <summary>Null means all branches.</summary>
    public int? BranchId { get; set; }

    /// <summary>Null means all sessions.</summary>
    public int? ScheduleSessionId { get; set; }

    [EnumDataType(typeof(ScheduleExceptionType))]
    public ScheduleExceptionType Type { get; set; }

    /// <summary>For the clinic only.</summary>
    [StringLength(ScheduleException.MaxReasonLength)]
    public string Reason { get; set; }
}

public class ScheduleExceptionDto : ScheduleExceptionBaseDto, IEntityDto
{
    public int Id { get; set; }
}

public class CreateScheduleExceptionDto : ScheduleExceptionBaseDto
{
    /// <summary>How many appointments the caller has seen that it affects.</summary>
    [Range(0, int.MaxValue)]
    public int ConfirmedAppointmentCount { get; set; }
}

public class GetScheduleExceptionsDto : PagedRequestDto
{
    /// <summary>Only what ends on this date or later.</summary>
    public DateOnly? From { get; set; }
}

/// <summary>Every value must be given on update, so that none changes by being left out.</summary>
public class ClinicSettingsDto
{
    [Required]
    public bool? AutoConfirm { get; set; }

    [Required]
    public int? MinNoticeMinutes { get; set; }

    [Required]
    public int? MaxDaysAhead { get; set; }

    [Required]
    public int? CancellationDeadlineHours { get; set; }

    /// <summary>Whether a deposit is kept when the patient cancels after the deadline.</summary>
    [Required]
    public bool? KeepDepositAfterDeadline { get; set; }

    [Required]
    public int? LateAfterMinutes { get; set; }

    [Required]
    public bool? BookingPaused { get; set; }
}
