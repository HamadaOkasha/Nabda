using Nabda.Scheduling;
using Shouldly;
using System;
using Xunit;
using static Nabda.Tests.Scheduling.ScheduleTestData;

namespace Nabda.Tests.Scheduling;

public class SessionOverlap_Tests
{
    private static readonly DateOnly Saturday = new(2027, 3, 6);

    private static bool Overlaps(ScheduleSession first, ScheduleSession second, params ScheduleException[] exceptions)
    {
        var result = SessionOverlap.Overlaps(first, second, exceptions);
        SessionOverlap.Overlaps(second, first, exceptions).ShouldBe(result);
        return result;
    }

    private static ScheduleSession On(DayOfWeek day, string start, string end, int id = 1, int branchId = 1)
    {
        return Session(start, end, day: day, id: id, branchId: branchId);
    }

    private static ScheduleSession Only(DateOnly date, ScheduleSession session)
    {
        session.ValidFrom = date;
        session.ValidTo = date;
        return session;
    }

    [Fact]
    public void Saturday_Night_Overlaps_Early_Sunday_In_Another_Branch()
    {
        var saturdayNight = On(DayOfWeek.Saturday, "22:00", "02:00");

        Overlaps(saturdayNight, On(DayOfWeek.Sunday, "01:00", "03:00", 2, 2)).ShouldBeTrue();
        Overlaps(saturdayNight, On(DayOfWeek.Sunday, "02:00", "03:00", 2, 2)).ShouldBeFalse();
        Overlaps(saturdayNight, On(DayOfWeek.Friday, "01:00", "03:00", 2, 2)).ShouldBeFalse();
    }

    [Fact]
    public void Same_Day_Sessions_May_Touch_But_Not_Overlap()
    {
        var morning = On(DayOfWeek.Monday, "09:00", "12:00");

        Overlaps(morning, On(DayOfWeek.Monday, "12:00", "14:00", 2)).ShouldBeFalse();
        Overlaps(morning, On(DayOfWeek.Monday, "11:59", "14:00", 2)).ShouldBeTrue();
        Overlaps(morning, On(DayOfWeek.Tuesday, "09:00", "12:00", 2)).ShouldBeFalse();
    }

    [Fact]
    public void Valid_Date_Ranges_Must_Meet()
    {
        var until = On(DayOfWeek.Monday, "09:00", "12:00");
        until.ValidTo = Monday;
        var after = On(DayOfWeek.Monday, "09:00", "12:00", 2);
        after.ValidFrom = Monday.AddDays(1);

        Overlaps(until, after).ShouldBeFalse();

        after.ValidFrom = Monday;
        Overlaps(until, after).ShouldBeTrue();
    }

    [Fact]
    public void The_Last_Night_Of_One_Range_Runs_Into_The_Next_Range()
    {
        var night = On(DayOfWeek.Saturday, "22:00", "02:00");
        night.ValidTo = Saturday;
        var sunday = On(DayOfWeek.Sunday, "01:00", "03:00", 2);
        sunday.ValidFrom = Saturday.AddDays(1);

        Overlaps(night, sunday).ShouldBeTrue();

        sunday.ValidFrom = Saturday.AddDays(2);
        Overlaps(night, sunday).ShouldBeFalse();
    }

    [Fact]
    public void An_Extra_Session_May_Replace_A_Cancelled_One()
    {
        var weekly = On(DayOfWeek.Monday, "09:00", "12:00");
        var extra = Only(Monday, On(DayOfWeek.Monday, "10:00", "11:00", 2));
        var cancelled = new ScheduleException { FromDate = Monday, ToDate = Monday, ScheduleSessionId = 1 };

        Overlaps(weekly, extra).ShouldBeTrue();
        Overlaps(weekly, extra, cancelled).ShouldBeFalse();

        // Cancellations do not let two weekly sessions overlap.
        Overlaps(weekly, On(DayOfWeek.Monday, "10:00", "11:00", 2), cancelled).ShouldBeTrue();
    }

    [Fact]
    public void An_Extra_Session_Is_Compared_With_The_Night_Before()
    {
        var night = On(DayOfWeek.Saturday, "22:00", "02:00");
        var sunday = Saturday.AddDays(1);
        var extra = Only(sunday, On(DayOfWeek.Sunday, "01:00", "03:00", 2));

        Overlaps(night, extra).ShouldBeTrue();
        Overlaps(night, extra, new ScheduleException { FromDate = Saturday, ToDate = Saturday }).ShouldBeFalse();
    }
}
