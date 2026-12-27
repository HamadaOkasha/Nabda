using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Bookings;

public static class BookingDates
{
    /// <summary>
    /// The dates whose booking locks a booking needs: the session date, and every Egypt date its blocked time touches.
    /// Two bookings whose times overlap always share one. Earliest first.
    /// </summary>
    public static IReadOnlyList<DateOnly> For(DateOnly sessionDate, DateTime? startUtc, DateTime? blockedUntilUtc)
    {
        var dates = new SortedSet<DateOnly> { sessionDate };

        if (startUtc != null)
        {
            // The end itself is free, so a booking ending at midnight does not touch the next day.
            var first = EgyptTime.Today(startUtc.Value);
            var last = EgyptTime.Today(blockedUntilUtc.Value.AddTicks(-1));

            for (var date = first; date <= last; date = date.AddDays(1))
            {
                dates.Add(date);
            }
        }

        return dates.ToList();
    }
}
