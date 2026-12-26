using Nabda.Scheduling;
using Shouldly;
using System;
using Xunit;
using static Nabda.Tests.Scheduling.ScheduleTestData;

namespace Nabda.Tests.Scheduling;

public class ScheduleRules_Tests
{
    [Fact]
    public void Session_Rules()
    {
        Session("09:00", "09:00").GetError().ShouldBe(ScheduleError.EqualTimes);
        Session("09:00", "12:00", slot: 4).GetError().ShouldBe(ScheduleError.SlotMinutesOutOfRange);
        Session("09:00", "12:00", slot: 241).GetError().ShouldBe(ScheduleError.SlotMinutesOutOfRange);
        Session("09:00", "12:00", capacity: 5).GetError().ShouldBe(ScheduleError.CapacityNotAllowed);
        Session("09:00", "12:00", mode: ScheduleMode.Hybrid).GetError().ShouldBe(ScheduleError.CapacityRequired);
        Session("09:00", "12:00", mode: ScheduleMode.DailyCapacity).GetError().ShouldBe(ScheduleError.CapacityRequired);
        Session("09:00", "10:00", reserved: 3).GetError().ShouldBe(ScheduleError.ReservedPlacesOutOfRange);
        Session("09:00", "12:00", mode: ScheduleMode.Hybrid, capacity: 2, reserved: 3).GetError()
            .ShouldBe(ScheduleError.ReservedPlacesOutOfRange);
        Session("22:00", "02:00", breaks: ("00:00", "01:00")).GetError().ShouldBeNull();
        Session("22:00", "02:00", breaks: ("21:00", "22:30")).GetError().ShouldBe(ScheduleError.BreakOutsideSession);
        Session("09:00", "12:00", breaks: ("11:00", "12:30")).GetError().ShouldBe(ScheduleError.BreakOutsideSession);
    }

    [Fact]
    public void Session_Date_Range_Rules()
    {
        var session = Session("09:00", "12:00");
        session.ValidFrom = Monday.AddDays(1);
        session.ValidTo = Monday;
        session.GetError().ShouldBe(ScheduleError.InvalidDateRange);

        session.ValidTo = Monday.AddDays(5);
        session.GetError().ShouldBe(ScheduleError.DayNotInDateRange);

        session.ValidTo = Monday.AddDays(7);
        session.GetError().ShouldBeNull();
    }

    [Fact]
    public void Exception_And_Settings_Rules()
    {
        var exception = new ScheduleException { FromDate = Monday, ToDate = Monday.AddDays(-1) };
        exception.GetError().ShouldBe(ScheduleError.InvalidDateRange);

        exception.ToDate = Monday;
        exception.StartTime = At("09:00");
        exception.GetError().ShouldBe(ScheduleError.IncompleteTimes);

        exception.EndTime = At("09:00");
        exception.GetError().ShouldBe(ScheduleError.EqualTimes);

        new DoctorSettings().GetError().ShouldBeNull();
        new DoctorSettings { CancellationDeadlineHours = 49 }.GetError().ShouldBe(ScheduleError.SettingOutOfRange);
    }
}
