namespace Nabda.Scheduling;

public enum ScheduleMode : byte
{
    /// <summary>Each patient gets a start time.</summary>
    Duration = 0,

    /// <summary>A number of patients per session, without start times.</summary>
    DailyCapacity = 1,

    /// <summary>Start times, with a limit on the total as well.</summary>
    Hybrid = 2
}
