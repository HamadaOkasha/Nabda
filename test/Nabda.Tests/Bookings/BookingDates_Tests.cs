using Nabda.Bookings;
using Nabda.Timing;
using Shouldly;
using System;
using System.Linq;
using Xunit;

namespace Nabda.Tests.Bookings;

public class BookingDates_Tests
{
    private static readonly DateOnly Monday = new(2030, 1, 7);

    [Theory]
    [InlineData(10, 0, 30, "07")]
    [InlineData(23, 30, 30, "07")] // Ends at midnight: the next day is free
    [InlineData(23, 45, 30, "07,08")]
    [InlineData(24, 0, 30, "07,08")] // After midnight: the session date and the calendar date
    public void Should_Lock_The_Session_Date_And_Every_Date_The_Time_Touches(int hour, int minute, int length, string days)
    {
        var start = EgyptTime.ToUtc(Monday.ToDateTime(TimeOnly.MinValue).AddHours(hour).AddMinutes(minute)).Value;

        var dates = BookingDates.For(Monday, start, start.AddMinutes(length));

        string.Join(",", dates.Select(d => d.ToString("dd"))).ShouldBe(days);
    }

    [Fact]
    public void Without_A_Time_Should_Lock_The_Session_Date()
    {
        BookingDates.For(Monday, null, null).ShouldBe(new[] { Monday });
    }
}
