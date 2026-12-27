using System;
using System.Linq;

namespace Nabda.Timing;

/// <summary>
/// Converts between UTC and Egypt local time, including daylight saving.
/// Local values are wall clock times with an unspecified kind.
/// </summary>
public static class EgyptTime
{
    private static readonly Lazy<TimeZoneInfo> LazyZone = new(() => FindZone("Africa/Cairo", "Egypt Standard Time"));

    public static TimeZoneInfo Zone => LazyZone.Value;

    public static TimeZoneInfo FindZone(params string[] ids)
    {
        foreach (var id in ids)
        {
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
            {
                continue;
            }

            if (!IsUpToDate(zone))
            {
                throw new InvalidOperationException(
                    $"The time zone data for '{id}' is out of date. Update the operating system or the tzdata package.");
            }

            return zone;
        }

        throw new InvalidOperationException(
            $"No time zone data for Egypt ({string.Join(", ", ids)}). Install the tzdata package or the Windows time zones.");
    }

    /// <summary>
    /// Egypt brought daylight saving back in 2023. Older data would shift every summer booking by an hour,
    /// and data with a wrong end date would do the same for the last days of summer.
    /// </summary>
    public static bool IsUpToDate(TimeZoneInfo zone)
    {
        return new[]
        {
            new DateTime(2024, 7, 1, 12, 0, 0, DateTimeKind.Utc),
            new DateTime(2024, 10, 31, 12, 0, 0, DateTimeKind.Utc)
        }.All(summer => zone.GetUtcOffset(summer) == TimeSpan.FromHours(3));
    }

    public static DateTime ToLocal(DateTime utc)
    {
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);
    }

    public static DateOnly Today(DateTime utcNow)
    {
        return DateOnly.FromDateTime(ToLocal(utcNow));
    }

    /// <summary>
    /// Returns null for a local time skipped in spring. A time repeated in autumn means the first of the two.
    /// </summary>
    public static DateTime? ToUtc(DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (Zone.IsInvalidTime(local))
        {
            return null;
        }

        // The first of two repeated times is the one with the larger offset.
        var offset = Zone.IsAmbiguousTime(local)
            ? Zone.GetAmbiguousTimeOffsets(local).Max()
            : Zone.GetUtcOffset(local);

        return DateTime.SpecifyKind(local - offset, DateTimeKind.Utc);
    }

    /// <summary>
    /// For the start or end of a period: a skipped local time means the moment the clocks jumped.
    /// </summary>
    public static DateTime ToUtcBoundary(DateTime local)
    {
        while (Zone.IsInvalidTime(DateTime.SpecifyKind(local, DateTimeKind.Unspecified)))
        {
            local = local.AddMinutes(1);
        }

        return ToUtc(local).Value;
    }
}
