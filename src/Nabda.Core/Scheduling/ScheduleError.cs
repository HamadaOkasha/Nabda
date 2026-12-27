namespace Nabda.Scheduling;

/// <summary>Why a session, exception or setting cannot be saved.</summary>
public enum ScheduleError
{
    EqualTimes,
    SlotMinutesOutOfRange,
    CapacityRequired,
    CapacityNotAllowed,
    ReservedPlacesOutOfRange,
    InvalidDateRange,
    DayNotInDateRange,
    BreakOutsideSession,
    IncompleteTimes,
    SettingOutOfRange
}
