using System;

namespace Nabda.Timing;

/// <summary>Working days in Egypt: every day but Friday and Saturday. Public holidays are not known, so a date is never too late.</summary>
public static class WorkingDays
{
    public static DateOnly Add(DateOnly date, int days)
    {
        while (days > 0)
        {
            date = date.AddDays(1);
            if (date.DayOfWeek != DayOfWeek.Friday && date.DayOfWeek != DayOfWeek.Saturday)
            {
                days--;
            }
        }

        return date;
    }
}
