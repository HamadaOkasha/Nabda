using System;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Scheduling;

/// <summary>Sessions of one doctor must not overlap, in any branch.</summary>
public static class SessionOverlap
{
    /// <summary>
    /// Compares wall clock times, including a session that runs past midnight into the next day's session.
    /// Cancelled occurrences are ignored only when one of the two is a one date session, so that an extra
    /// session can replace a cancelled one. Check again when an exception is edited or deleted.
    /// </summary>
    public static bool Overlaps(ScheduleSession first, ScheduleSession second, IReadOnlyCollection<ScheduleException> exceptions)
    {
        var from = Max(first.ValidFrom, second.ValidFrom.AddDays(-1));
        var to = Min(first.ValidTo ?? DateOnly.MaxValue, second.ValidTo?.AddDays(1) ?? DateOnly.MaxValue);
        var ignoreCancelled = first.IsOneDate || second.IsOneDate;

        var date = from.AddDays(((int)first.DayOfWeek - (int)from.DayOfWeek + 7) % 7);

        // The pattern repeats every week. Three weeks are enough to get past the edges of both date ranges.
        for (var week = 0; week < 3 && date <= to; week++, date = date.AddDays(7))
        {
            if (!first.OccursOn(date) || ignoreCancelled && exceptions.Any(e => e.Cancels(first, date)))
            {
                continue;
            }

            var start = date.ToDateTime(first.StartTime);

            foreach (var otherDate in new[] { date.AddDays(-1), date, date.AddDays(1) })
            {
                if (!second.OccursOn(otherDate) || ignoreCancelled && exceptions.Any(e => e.Cancels(second, otherDate)))
                {
                    continue;
                }

                var otherStart = otherDate.ToDateTime(second.StartTime);
                if (start < otherStart + second.Length && otherStart < start + first.Length)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
}
