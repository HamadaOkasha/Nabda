using System;

namespace Nabda.Subscriptions;

public static class SubscriptionDates
{
    /// <summary>
    /// The last day of a period: the day before the same day of the month, <paramref name="months"/> later. In a shorter
    /// month its last day counts: from 31 January, the next periods start on 28 February and 31 March.
    /// </summary>
    /// <param name="anchorDay">The day of the month on which the first period started.</param>
    public static DateOnly GetEnd(DateOnly start, int months, int anchorDay)
    {
        var next = new DateOnly(start.Year, start.Month, 1).AddMonths(months);
        var day = Math.Min(anchorDay, DateTime.DaysInMonth(next.Year, next.Month));

        return next.AddDays(day - 2);
    }
}
