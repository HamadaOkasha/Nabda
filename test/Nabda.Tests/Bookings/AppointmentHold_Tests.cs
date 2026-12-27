using Nabda.Bookings;
using Shouldly;
using System;
using Xunit;

namespace Nabda.Tests.Bookings;

public class AppointmentHold_Tests
{
    private static readonly DateTime Now = new(2030, 1, 7, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Should_Live_Ten_Minutes()
    {
        var hold = NewHold();

        hold.IsLive(Now.AddMinutes(10).AddTicks(-1)).ShouldBeTrue();
        hold.IsLive(Now.AddMinutes(10)).ShouldBeFalse();
    }

    [Fact]
    public void Should_Be_Extended_Once_To_Thirty_Minutes_From_Then()
    {
        var hold = NewHold();

        hold.TryExtendForReceipt(Now.AddMinutes(9)).ShouldBeTrue();
        hold.ExpiresAt.ShouldBe(Now.AddMinutes(39));
        hold.TryExtendForReceipt(Now.AddMinutes(20)).ShouldBeFalse();
        hold.ExpiresAt.ShouldBe(Now.AddMinutes(39));
    }

    [Fact]
    public void An_Expired_Released_Or_Used_Hold_Should_Not_Come_Back()
    {
        var expired = NewHold();
        expired.TryExtendForReceipt(Now.AddMinutes(10)).ShouldBeFalse();
        expired.TryRelease(Now.AddMinutes(10)).ShouldBeFalse();

        var released = NewHold();
        released.TryRelease(Now).ShouldBeTrue();
        released.ReleasedAt.ShouldBe(Now);
        released.IsLive(Now).ShouldBeFalse();
        released.TryExtendForReceipt(Now).ShouldBeFalse();

        var used = NewHold();
        used.AppointmentId = 1;
        used.IsLive(Now).ShouldBeFalse();
        used.TryRelease(Now).ShouldBeFalse();
    }

    [Fact]
    public void The_Query_Should_Agree_With_IsLive()
    {
        var holds = new[]
        {
            NewHold(), new AppointmentHold { ExpiresAt = Now }, new AppointmentHold { ExpiresAt = Now.AddHours(1), ReleasedAt = Now },
            new AppointmentHold { ExpiresAt = Now.AddHours(1), AppointmentId = 1 }
        };
        var query = AppointmentHold.LiveAt(Now).Compile();

        foreach (var hold in holds)
        {
            query(hold).ShouldBe(hold.IsLive(Now));
        }
    }

    private static AppointmentHold NewHold()
    {
        var hold = new AppointmentHold();
        hold.Start(Now);

        return hold;
    }
}
