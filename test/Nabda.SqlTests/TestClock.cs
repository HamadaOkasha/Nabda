using Abp.Timing;
using System;

namespace Nabda.SqlTests;

/// <summary>The system clock, which a test can move forward.</summary>
public class TestClock : IClockProvider
{
    public TimeSpan Offset { get; set; }

    public DateTime Now => DateTime.UtcNow + Offset;

    public DateTimeKind Kind => DateTimeKind.Utc;

    public bool SupportsMultipleTimezone => false;

    public DateTime Normalize(DateTime dateTime) => ClockProviders.Utc.Normalize(dateTime);
}
