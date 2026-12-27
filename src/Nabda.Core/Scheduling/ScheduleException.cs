using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Scheduling;

public enum ScheduleExceptionType : byte
{
    Leave = 0,
    Closure = 1
}

/// <summary>
/// Leave or closure. Without times it cancels the sessions that start on these dates.
/// With times it blocks that period on each date; an end before the start means the next day.
/// When <see cref="ScheduleSessionId"/> is set, the dates and times belong to that session, like its breaks.
/// </summary>
public class ScheduleException : FullAuditedEntity<int>, IHasOwnerDoctor
{
    public const int MaxReasonLength = 500;

    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    public DateOnly FromDate { get; set; }

    public DateOnly ToDate { get; set; }

    public TimeOnly? StartTime { get; set; }

    public TimeOnly? EndTime { get; set; }

    /// <summary>Null means all branches.</summary>
    public int? BranchId { get; set; }

    /// <summary>Null means all sessions.</summary>
    public int? ScheduleSessionId { get; set; }

    public ScheduleExceptionType Type { get; set; }

    [StringLength(MaxReasonLength)]
    public string Reason { get; set; }

    public bool AppliesTo(ScheduleSession session)
    {
        return (BranchId == null || BranchId == session.BranchId) &&
               (ScheduleSessionId == null || ScheduleSessionId == session.Id);
    }

    /// <summary>Whether the whole session starting on this date is cancelled.</summary>
    public bool Cancels(ScheduleSession session, DateOnly sessionDate)
    {
        return StartTime == null && AppliesTo(session) && sessionDate >= FromDate && sessionDate <= ToDate;
    }

    public ScheduleError? GetError()
    {
        if (ToDate < FromDate)
        {
            return ScheduleError.InvalidDateRange;
        }

        if (StartTime.HasValue != EndTime.HasValue)
        {
            return ScheduleError.IncompleteTimes;
        }

        if (StartTime != null && StartTime == EndTime)
        {
            return ScheduleError.EqualTimes;
        }

        return null;
    }
}
