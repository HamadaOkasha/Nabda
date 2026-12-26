using Abp.Timing;
using System;

namespace Nabda.SqlTests;

/// <summary>The system clock, which a test can move forward.</summary>
public class TestClock : IClockProvider
{
    public TimeSpan Offset { get; set; }

    public DateTime Now => DateTime.Now + Offset;

    public DateTimeKind Kind => DateTimeKind.Unspecified;

    public bool SupportsMultipleTimezone => false;

    public DateTime Normalize(DateTime dateTime) => dateTime;
}
