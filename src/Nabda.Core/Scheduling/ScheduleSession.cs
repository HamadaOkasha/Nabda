using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Scheduling;

/// <summary>
/// A weekly session of a doctor in one branch. When <see cref="ValidFrom"/> equals <see cref="ValidTo"/>
/// it is an extra session on that date only. An end time before the start time means the next day.
/// </summary>
public class ScheduleSession : FullAuditedEntity<int>, IHasOwnerDoctor
{
    public const int MinSlotMinutes = 5;
    public const int MaxSlotMinutes = 240;
    public static readonly DateOnly MinDate = new(2000, 1, 1);
    public static readonly DateOnly MaxDate = new(2100, 12, 31);

    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    public int BranchId { get; set; }

    public DayOfWeek DayOfWeek { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    public ScheduleMode Mode { get; set; }

    /// <summary>Not used in <see cref="ScheduleMode.DailyCapacity"/>.</summary>
    public int SlotMinutes { get; set; }

    /// <summary>Null in <see cref="ScheduleMode.Duration"/>.</summary>
    public int? Capacity { get; set; }

    /// <summary>The last places of the session, which cannot be booked online.</summary>
    public int ClinicReservedSlots { get; set; }

    public bool OnlineBookingEnabled { get; set; }

    public DateOnly ValidFrom { get; set; }

    public DateOnly? ValidTo { get; set; }

    public virtual ICollection<ScheduleBreak> Breaks { get; set; } = new List<ScheduleBreak>();

    /// <summary>Empty means all services of the branch.</summary>
    public virtual ICollection<SessionService> Services { get; set; } = new List<SessionService>();

    public bool IsOneDate => ValidFrom == ValidTo;

    /// <summary>Wall clock length, also past midnight.</summary>
    public TimeSpan Length => EndTime - StartTime;

    public bool OccursOn(DateOnly date)
    {
        return date.DayOfWeek == DayOfWeek && date >= ValidFrom && (ValidTo == null || date <= ValidTo);
    }

    /// <summary>When the session of a day ends. One that was deleted since is taken to end with the day.</summary>
    public static DateTime GetEndUtc(ScheduleSession session, DateOnly date)
    {
        return EgyptTime.ToUtcBoundary(session == null
            ? date.ToDateTime(new TimeOnly(23, 59))
            : date.ToDateTime(session.StartTime) + session.Length);
    }

    /// <summary>A break earlier than the session start belongs to the next day.</summary>
    public (TimeSpan From, TimeSpan To) GetOffsets(ScheduleBreak scheduleBreak)
    {
        return (scheduleBreak.StartTime - StartTime, scheduleBreak.EndTime - StartTime);
    }

    /// <summary>
    /// Start of each place, counted from the session start: whole slots, restarting after each break.
    /// Empty in <see cref="ScheduleMode.DailyCapacity"/>.
    /// </summary>
    public IReadOnlyList<TimeSpan> GetPlaceOffsets()
    {
        var places = new List<TimeSpan>();
        if (Mode == ScheduleMode.DailyCapacity || SlotMinutes <= 0)
        {
            return places;
        }

        var slot = TimeSpan.FromMinutes(SlotMinutes);
        var start = TimeSpan.Zero;
        var periodEnds = Breaks.Select(GetOffsets).OrderBy(b => b.From).Append((From: Length, To: Length));

        foreach (var (breakFrom, breakTo) in periodEnds)
        {
            for (var place = start; place + slot <= breakFrom; place += slot)
            {
                places.Add(place);
            }

            start = breakTo > start ? breakTo : start;
        }

        return places;
    }

    public ScheduleError? GetError()
    {
        if (StartTime == EndTime)
        {
            return ScheduleError.EqualTimes;
        }

        if (ValidFrom < MinDate || ValidFrom > MaxDate || ValidTo < ValidFrom || ValidTo > MaxDate)
        {
            return ScheduleError.InvalidDateRange;
        }

        var firstDate = ValidFrom.AddDays(((int)DayOfWeek - (int)ValidFrom.DayOfWeek + 7) % 7);
        if (firstDate > ValidTo)
        {
            return ScheduleError.DayNotInDateRange;
        }

        foreach (var (from, to) in Breaks.Select(GetOffsets))
        {
            if (from >= to || to > Length)
            {
                return ScheduleError.BreakOutsideSession;
            }
        }

        if (Mode != ScheduleMode.DailyCapacity && (SlotMinutes < MinSlotMinutes || SlotMinutes > MaxSlotMinutes))
        {
            return ScheduleError.SlotMinutesOutOfRange;
        }

        if (Mode == ScheduleMode.Duration && Capacity != null)
        {
            return ScheduleError.CapacityNotAllowed;
        }

        if (Mode != ScheduleMode.Duration && !(Capacity > 0))
        {
            return ScheduleError.CapacityRequired;
        }

        var places = Mode == ScheduleMode.DailyCapacity ? Capacity.Value : GetPlaceOffsets().Count;
        if (Mode == ScheduleMode.Hybrid)
        {
            places = Math.Min(places, Capacity.Value);
        }

        if (ClinicReservedSlots < 0 || ClinicReservedSlots > places)
        {
            return ScheduleError.ReservedPlacesOutOfRange;
        }

        return null;
    }
}
