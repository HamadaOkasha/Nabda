using Nabda.Subscriptions;
using Shouldly;
using System;
using Xunit;

namespace Nabda.Tests.Subscriptions;

public class SubscriptionDates_Tests
{
    [Theory]
    [InlineData("2027-01-10", 1, 10, "2027-02-09")]
    [InlineData("2027-01-01", 1, 1, "2027-01-31")]
    [InlineData("2027-01-10", 12, 10, "2028-01-09")]
    // Begun on the 31st: 28 February, then again 31 March
    [InlineData("2027-01-31", 1, 31, "2027-02-27")]
    [InlineData("2027-02-28", 1, 31, "2027-03-30")]
    [InlineData("2028-01-31", 1, 31, "2028-02-28")]
    [InlineData("2027-12-15", 1, 15, "2028-01-14")]
    public void A_Period_Should_End_The_Day_Before_The_Same_Day_Of_The_Month(
        string start, int months, int anchorDay, string end)
    {
        SubscriptionDates.GetEnd(DateOnly.Parse(start), months, anchorDay).ShouldBe(DateOnly.Parse(end));
    }
}
