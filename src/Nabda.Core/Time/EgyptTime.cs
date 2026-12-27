using Abp.Timing;
using System;

namespace Nabda.Time;

/// <summary>Dates that people read on documents and calendars are dates in Egypt. Timestamps stay in UTC.</summary>
public static class EgyptTime
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");

    public static DateOnly Today => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(Clock.Now, DateTimeKind.Utc), Zone));
}
