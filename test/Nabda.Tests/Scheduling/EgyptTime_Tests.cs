using Nabda.Timing;
using Shouldly;
using System;
using Xunit;

namespace Nabda.Tests.Scheduling;

public class EgyptTime_Tests
{
    [Fact]
    public void Converts_Both_Ways_In_Winter_And_Summer()
    {
        EgyptTime.ToUtc(new DateTime(2027, 1, 10, 12, 0, 0)).ShouldBe(new DateTime(2027, 1, 10, 10, 0, 0));
        EgyptTime.ToUtc(new DateTime(2027, 7, 10, 12, 0, 0)).ShouldBe(new DateTime(2027, 7, 10, 9, 0, 0));
        EgyptTime.ToLocal(new DateTime(2027, 7, 10, 9, 0, 0)).ShouldBe(new DateTime(2027, 7, 10, 12, 0, 0));
        EgyptTime.Today(new DateTime(2027, 7, 10, 21, 30, 0)).ShouldBe(new DateOnly(2027, 7, 11));
    }

    [Fact]
    public void Handles_The_Skipped_And_The_Repeated_Hour()
    {
        var skipped = new DateTime(2027, 4, 30, 0, 30, 0);
        EgyptTime.ToUtc(skipped).ShouldBeNull();
        EgyptTime.ToUtcBoundary(skipped).ShouldBe(new DateTime(2027, 4, 29, 22, 0, 0));

        EgyptTime.ToUtc(new DateTime(2027, 10, 28, 23, 30, 0)).ShouldBe(new DateTime(2027, 10, 28, 20, 30, 0));
    }

    [Theory]
    [InlineData("Africa/Cairo")]
    [InlineData("Egypt Standard Time")]
    public void Finds_The_Zone_By_Either_Id(string id)
    {
        EgyptTime.FindZone(id).ShouldNotBeNull();
    }

    [Theory]
    [InlineData(31, true)]
    [InlineData(30, false)]
    public void Rejects_Data_That_Ends_Summer_Time_Early(int lastSummerDay, bool upToDate)
    {
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            new DateTime(2024, 1, 1),
            new DateTime(2024, 12, 31),
            TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 4, 26),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 23, 59, 0), 10, lastSummerDay));
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(2), "Test", "Test", "Test", [rule]);

        EgyptTime.IsUpToDate(zone).ShouldBe(upToDate);
    }

    [Fact]
    public void Fails_Clearly_Without_Zone_Data()
    {
        Should.Throw<InvalidOperationException>(() => EgyptTime.FindZone("No/Such_Zone")).Message.ShouldContain("tzdata");
    }
}
