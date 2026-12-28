using Nabda.Scheduling;
using Shouldly;
using System;
using System.Linq;
using Xunit;
using static Nabda.Tests.Scheduling.ScheduleTestData;

namespace Nabda.Tests.Scheduling;

public class SlotCalculator_Tests
{
    private static readonly DateOnly Thursday = Monday.AddDays(3);

    [Theory]
    [InlineData(ScheduleMode.Duration, null)]
    [InlineData(ScheduleMode.Hybrid, 10)]
    public void Spec_10_3_Example_Has_Ten_Places(ScheduleMode mode, int? capacity)
    {
        var session = Session("09:00", "13:00", 20, mode, capacity, breaks: ("11:00", "11:30"));

        var slots = Request(session, duration: 20).SlotsOn(Monday);

        slots.Available().ShouldBe(
        [
            "09:00", "09:20", "09:40", "10:00", "10:20", "10:40", "11:30", "11:50", "12:10", "12:30"
        ]);
        slots.Count.ShouldBe(10);
        session.GetError().ShouldBeNull();
    }

    [Fact]
    public void Service_Longer_Than_The_Slot_Must_Avoid_Breaks_And_The_Session_End()
    {
        var session = Session("09:00", "12:00", breaks: ("10:00", "10:30"));

        var slots = Request(session, duration: 60).SlotsOn(Monday);

        slots.At("09:00").IsAvailable.ShouldBeTrue();
        slots.At("09:30").Reason.ShouldBe(SlotUnavailableReason.Break);
        slots.At("10:30").IsAvailable.ShouldBeTrue();
        slots.At("11:30").Reason.ShouldBe(SlotUnavailableReason.DoesNotFit);
    }

    [Fact]
    public void Buffer_May_Run_Past_The_Session_End()
    {
        var slot = Request(Session("09:00", "10:00"), buffer: 30).SlotsOn(Monday).At("09:30");

        slot.IsAvailable.ShouldBeTrue();
        slot.BlockedUntilUtc.ShouldBe(Utc(Monday, "10:30"));
    }

    [Fact]
    public void Breaks_After_Midnight_Belong_To_The_Session_Of_The_Day_Before()
    {
        var session = Session("22:00", "02:00", day: DayOfWeek.Thursday, breaks: ("00:30", "01:00"));
        var request = Request(session);
        var friday = Thursday.AddDays(1);

        SlotCalculator.GetSlots(request, Thursday, friday).Times().ShouldBe(
            ["22:00", "22:30", "23:00", "23:30", "00:00", "01:00", "01:30"]);

        var afterMidnight = request.SlotsOn(friday);
        afterMidnight.Times().ShouldBe(["00:00", "01:00", "01:30"]);
        afterMidnight.ShouldAllBe(s => s.SessionDate == Thursday && s.Date == friday);
    }

    [Fact]
    public void Spring_Forward_Skips_The_Missing_Hour()
    {
        // Clocks jump from 00:00 to 01:00 on Friday 30 April 2027.
        var session = Session("20:00", "02:00", 20, day: DayOfWeek.Thursday);
        var date = new DateOnly(2027, 4, 29);

        var request = Request(session, duration: 20) with { NowUtc = Utc(date.AddDays(-2), "12:00") };

        var slots = SlotCalculator.GetSlots(request, date, date.AddDays(1));

        slots.Count.ShouldBe(15);
        slots.ShouldAllBe(s => s.IsAvailable);
        slots.ShouldNotContain(s => s.StartTime.Value.Hour == 0);
        slots.At("20:00").StartUtc.ShouldBe(new DateTime(2027, 4, 29, 18, 0, 0, DateTimeKind.Utc));
        slots.At("23:40").EndUtc.ShouldBe(slots.At("01:00").StartUtc);
        slots.At("01:40").EndUtc.ShouldBe(new DateTime(2027, 4, 29, 23, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void Fall_Back_Uses_The_First_Of_The_Repeated_Hour()
    {
        // Clocks go back from 00:00 to 23:00 on Thursday 28 October 2027.
        var session = Session("20:00", "02:00", 20, day: DayOfWeek.Thursday);
        var date = new DateOnly(2027, 10, 28);

        var request = Request(session, duration: 20) with { NowUtc = Utc(date.AddDays(-2), "12:00") };

        var slots = SlotCalculator.GetSlots(request, date, date.AddDays(1));

        slots.Count.ShouldBe(18);
        slots.ShouldAllBe(s => s.IsAvailable);
        slots.At("23:00").StartUtc.ShouldBe(new DateTime(2027, 10, 28, 20, 0, 0, DateTimeKind.Utc));
        slots.At("23:40").EndUtc.ShouldBe(new DateTime(2027, 10, 28, 21, 0, 0, DateTimeKind.Utc));
        slots.At("00:00").StartUtc.ShouldBe(new DateTime(2027, 10, 28, 22, 0, 0, DateTimeKind.Utc));
        slots.At("01:40").EndUtc.ShouldBe(new DateTime(2027, 10, 29, 0, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void Reserved_Places_Stay_Free_Even_For_A_Long_Service()
    {
        var session = Session("09:00", "12:00", reserved: 2);

        var online = Request(session, duration: 60).SlotsOn(Monday);
        online.At("10:00").IsAvailable.ShouldBeTrue();
        online.At("10:30").Reason.ShouldBe(SlotUnavailableReason.Reserved);
        online.At("11:00").Reason.ShouldBe(SlotUnavailableReason.Reserved);

        var clinic = Request(session, duration: 60, channel: SlotChannel.Clinic).SlotsOn(Monday);
        clinic.At("10:30").IsAvailable.ShouldBeTrue();
        clinic.At("10:30").UsesReservedSlot.ShouldBeFalse();
        clinic.At("11:00").IsAvailable.ShouldBeTrue();
        clinic.At("11:00").UsesReservedSlot.ShouldBeTrue();
    }

    [Fact]
    public void An_Online_Buffer_Does_Not_Take_A_Reserved_Place()
    {
        var slots = Request(Session("09:00", "11:00", reserved: 1), buffer: 10).SlotsOn(Monday);

        slots.At("09:30").IsAvailable.ShouldBeTrue();
        slots.At("10:00").Reason.ShouldBe(SlotUnavailableReason.Reserved);
    }

    [Fact]
    public void Duration_Mode_Is_Limited_To_The_Number_Of_Places()
    {
        // Three places, one of them reserved. Walk-ins have no time but count.
        var request = Request(Session("09:00", "10:30", reserved: 1)) with
        {
            Bookings = [Untimed(Monday), Untimed(Monday)]
        };

        request.SlotsOn(Monday).At("09:00").Reason.ShouldBe(SlotUnavailableReason.Full);
        (request with { Channel = SlotChannel.Clinic }).SlotsOn(Monday).At("09:00").IsAvailable.ShouldBeTrue();

        var full = request with { Channel = SlotChannel.Clinic, Bookings = [.. request.Bookings, Untimed(Monday)] };
        full.SlotsOn(Monday).ShouldAllBe(s => s.Reason == SlotUnavailableReason.Full);
    }

    [Fact]
    public void Daily_Capacity_Keeps_The_Reserved_Places_For_The_Clinic()
    {
        var session = Session("09:00", "13:00", 0, ScheduleMode.DailyCapacity, capacity: 10, reserved: 3);
        var online = Request(session) with { Bookings = [.. Enumerable.Range(0, 6).Select(_ => Untimed(Monday))] };

        var slot = online.SlotsOn(Monday).ShouldHaveSingleItem();
        slot.StartUtc.ShouldBeNull();
        slot.IsAvailable.ShouldBeTrue();
        SlotCalculator.GetSlot(online, 1, Monday, null).ShouldBe(slot);

        online = online with { Bookings = [.. online.Bookings, Untimed(Monday)] };
        online.SlotsOn(Monday).Single().Reason.ShouldBe(SlotUnavailableReason.Full);

        // The clinic uses the reserved places first.
        var clinic = (online with { Channel = SlotChannel.Clinic }).SlotsOn(Monday).Single();
        clinic.IsAvailable.ShouldBeTrue();
        clinic.UsesReservedSlot.ShouldBeTrue();

        var reservedUsed = online with
        {
            Channel = SlotChannel.Clinic,
            Bookings = [.. online.Bookings, .. Enumerable.Range(0, 3).Select(_ => Untimed(Monday, reserved: true))]
        };
        reservedUsed.SlotsOn(Monday).Single().Reason.ShouldBe(SlotUnavailableReason.Full);
        reservedUsed.SlotsOn(Monday).Single().UsesReservedSlot.ShouldBeFalse();
    }

    [Fact]
    public void Hybrid_Limits_The_Total_As_Well_As_The_Times()
    {
        var session = Session("09:00", "17:00", mode: ScheduleMode.Hybrid, capacity: 4, reserved: 1);
        var request = Request(session) with
        {
            Bookings =
            [
                Booking(Monday, "09:00", "09:30"), Booking(Monday, "09:30", "10:00"), Booking(Monday, "10:00", "10:30")
            ]
        };

        var online = request.SlotsOn(Monday);
        online.At("09:00").Reason.ShouldBe(SlotUnavailableReason.Busy);
        online.At("10:30").Reason.ShouldBe(SlotUnavailableReason.Full);
        (request with { Channel = SlotChannel.Clinic }).SlotsOn(Monday).At("10:30").IsAvailable.ShouldBeTrue();
    }

    [Fact]
    public void A_Booking_In_Another_Branch_Blocks_The_Time_With_Its_Buffer()
    {
        var request = Request(Session("09:00", "11:00")) with
        {
            Bookings = [Booking(Monday, "08:45", "09:40", sessionId: 9)]
        };

        var slots = request.SlotsOn(Monday);

        slots.At("09:00").Reason.ShouldBe(SlotUnavailableReason.Busy);
        slots.At("09:30").Reason.ShouldBe(SlotUnavailableReason.Busy);
        slots.At("10:00").IsAvailable.ShouldBeTrue();
    }

    [Fact]
    public void Touching_Intervals_Do_Not_Overlap()
    {
        var request = Request(Session("09:00", "10:30")) with
        {
            Bookings = [Booking(Monday, "09:00", "09:30", sessionId: 9), Booking(Monday, "10:00", "10:30", sessionId: 9)]
        };

        request.SlotsOn(Monday).Available().ShouldBe(["09:30"]);
    }

    [Fact]
    public void Notice_Applies_To_Online_Booking_Only()
    {
        var request = Request(Session("08:00", "10:00")) with { NowUtc = Utc(Monday, "08:15") };

        var online = request.SlotsOn(Monday);
        online.At("08:00").Reason.ShouldBe(SlotUnavailableReason.Past);
        online.At("08:30").Reason.ShouldBe(SlotUnavailableReason.TooSoon);
        online.At("09:30").IsAvailable.ShouldBeTrue();

        (request with { Channel = SlotChannel.Clinic }).SlotsOn(Monday).Available()
            .ShouldBe(["08:30", "09:00", "09:30"]);
    }

    [Theory]
    [InlineData(SlotChannel.Online)]
    [InlineData(SlotChannel.Clinic)]
    public void Horizon_Applies_To_Every_Channel(SlotChannel channel)
    {
        var request = Request(Session("09:00", "10:00"), channel: channel) with
        {
            NowUtc = Utc(Monday, "07:00"),
            Settings = new DoctorSettings { MaxDaysAhead = 7 }
        };

        request.SlotsOn(Monday.AddDays(7)).ShouldAllBe(s => s.IsAvailable);
        request.SlotsOn(Monday.AddDays(14)).ShouldAllBe(s => s.Reason == SlotUnavailableReason.BeyondHorizon);
    }

    [Fact]
    public void An_Extra_Session_Replaces_A_Cancelled_One()
    {
        var weekly = Session("09:00", "10:00");
        var extra = Session("14:00", "15:00", id: 2);
        extra.ValidFrom = Monday;
        extra.ValidTo = Monday;
        var request = Request(weekly) with
        {
            Sessions = [weekly, extra],
            Exceptions = [new ScheduleException { FromDate = Monday, ToDate = Monday, ScheduleSessionId = 1 }]
        };

        request.SlotsOn(Monday).Available().ShouldBe(["14:00", "14:30"]);
        request.SlotsOn(Monday).At("09:00").Reason.ShouldBe(SlotUnavailableReason.Away);
        request.SlotsOn(Monday.AddDays(7)).Available().ShouldBe(["09:00", "09:30"]);
    }

    [Fact]
    public void Exceptions_Respect_Branch_And_Times()
    {
        var request = Request(Session("09:00", "11:00"));
        ScheduleException Leave(int? branchId, string start = null, string end = null) => new()
        {
            FromDate = Monday,
            ToDate = Monday,
            BranchId = branchId,
            StartTime = start == null ? null : At(start),
            EndTime = end == null ? null : At(end)
        };

        (request with { Exceptions = [Leave(2)] }).SlotsOn(Monday).ShouldAllBe(s => s.IsAvailable);
        (request with { Exceptions = [Leave(null)] }).SlotsOn(Monday).Available().ShouldBeEmpty();
        (request with { Exceptions = [Leave(BranchId, "09:30", "10:15")] }).SlotsOn(Monday).Available()
            .ShouldBe(["09:00", "10:30"]);
    }

    [Fact]
    public void Timed_Leave_Of_The_Next_Calendar_Day_Reaches_A_Session_Past_Midnight()
    {
        var friday = Thursday.AddDays(1);
        var request = Request(Session("23:00", "01:00", day: DayOfWeek.Thursday)) with
        {
            Exceptions =
            [
                new ScheduleException { FromDate = friday, ToDate = friday, StartTime = At("00:00"), EndTime = At("00:30") }
            ]
        };

        SlotCalculator.GetSlots(request, Thursday, friday).Available().ShouldBe(["23:00", "23:30", "00:30"]);
    }

    [Fact]
    public void Daily_Capacity_Session_Is_Away_When_Leave_Covers_It()
    {
        var request = Request(Session("09:00", "11:00", 0, ScheduleMode.DailyCapacity, capacity: 5));
        ScheduleException Leave(string end) => new()
        {
            FromDate = Monday, ToDate = Monday, StartTime = At("08:00"), EndTime = At(end)
        };

        (request with { Exceptions = [Leave("10:00")] }).SlotsOn(Monday).Single().IsAvailable.ShouldBeTrue();
        (request with { Exceptions = [Leave("10:45")] }).SlotsOn(Monday).Single().Reason
            .ShouldBe(SlotUnavailableReason.Away);
    }

    [Fact]
    public void Unoffered_Places_Are_Not_Listed()
    {
        var session = Session("09:00", "10:00");
        var request = Request(session);

        (request with { Branch = request.Branch with { IsActive = false } }).SlotsOn(Monday).ShouldBeEmpty();
        (request with { Branch = request.Branch with { IsPublished = false } }).SlotsOn(Monday).ShouldBeEmpty();
        (request with { Service = request.Service with { IsActive = false } }).SlotsOn(Monday).ShouldBeEmpty();
        (request with { Service = request.Service with { BranchIds = [2] } }).SlotsOn(Monday).ShouldBeEmpty();

        var notBookable = request with { Service = request.Service with { BookingEnabled = false } };
        notBookable.SlotsOn(Monday).ShouldBeEmpty();
        (notBookable with { Channel = SlotChannel.Clinic }).SlotsOn(Monday).Count.ShouldBe(2);

        session.OnlineBookingEnabled = false;
        request.SlotsOn(Monday).ShouldBeEmpty();
        (request with { Channel = SlotChannel.Clinic }).SlotsOn(Monday).Count.ShouldBe(2);
        SlotCalculator.GetSlot(request, 1, Monday, Utc(Monday, "09:00")).ShouldBeNull();

        session.OnlineBookingEnabled = true;
        session.Services = [new SessionService { ServiceId = ServiceId + 1 }];
        request.SlotsOn(Monday).ShouldBeEmpty();
        session.Services = [new SessionService { ServiceId = ServiceId }];
        request.SlotsOn(Monday).Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("09:00", "13:00", "08:00", "10:00", "10:00,10:30,11:00,11:30,12:00,12:30")] // starts before
    [InlineData("09:00", "13:00", "08:00", "14:00", "")] // covers all of it
    [InlineData("09:00", "13:00", "12:00", "14:00", "09:00,09:30,10:00,10:30,11:00,11:30")] // ends after
    [InlineData("22:00", "02:00", "00:30", "01:00", "22:00,22:30,23:00,23:30,00:00,01:00,01:30")] // after midnight
    [InlineData("22:00", "02:00", "21:00", "22:30", "22:30,23:00,23:30,00:00,00:30,01:00,01:30")]
    [InlineData("09:30", "11:00", "09:00", "10:00", "10:00,10:30")] // the session start moved from 09:00
    public void Timed_Leave_Of_One_Session(string start, string end, string from, string to, string available)
    {
        var request = Request(Session(start, end)) with
        {
            Exceptions =
            [
                new ScheduleException
                {
                    FromDate = Monday, ToDate = Monday, ScheduleSessionId = 1, StartTime = At(from), EndTime = At(to)
                }
            ]
        };

        SlotCalculator.GetSlots(request, Monday, Monday.AddDays(1)).Available()
            .ShouldBe(available.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData(1, true)]
    public void Leave_Over_Several_Days_Includes_Both_Ends(int? sessionId, bool timed)
    {
        var request = Request(Session("09:00", "10:00")) with
        {
            Exceptions =
            [
                new ScheduleException
                {
                    FromDate = Monday.AddDays(7),
                    ToDate = Monday.AddDays(14),
                    ScheduleSessionId = sessionId,
                    StartTime = timed ? At("09:00") : null,
                    EndTime = timed ? At("09:30") : null
                }
            ]
        };
        string[] during = timed ? ["09:30"] : [];

        request.SlotsOn(Monday).Available().ShouldBe(["09:00", "09:30"]);
        request.SlotsOn(Monday.AddDays(7)).Available().ShouldBe(during);
        request.SlotsOn(Monday.AddDays(14)).Available().ShouldBe(during);
        request.SlotsOn(Monday.AddDays(21)).Available().ShouldBe(["09:00", "09:30"]);
    }

    [Fact]
    public void Daily_Capacity_Respects_Past_Notice_And_Horizon()
    {
        var request = Request(Session("09:00", "11:00", 0, ScheduleMode.DailyCapacity, capacity: 5)) with
        {
            Settings = new DoctorSettings { MaxDaysAhead = 7 }
        };
        Slot On(string now, SlotChannel channel, int days = 0) =>
            (request with { NowUtc = Utc(Monday, now), Channel = channel }).SlotsOn(Monday.AddDays(days)).Single();

        On("11:00", SlotChannel.Clinic).Reason.ShouldBe(SlotUnavailableReason.Past);
        On("10:59", SlotChannel.Clinic).IsAvailable.ShouldBeTrue();
        On("08:01", SlotChannel.Online).Reason.ShouldBe(SlotUnavailableReason.TooSoon);
        On("08:01", SlotChannel.Clinic).IsAvailable.ShouldBeTrue();
        On("08:00", SlotChannel.Online).IsAvailable.ShouldBeTrue();
        On("08:00", SlotChannel.Online, days: 7).IsAvailable.ShouldBeTrue();
        On("08:00", SlotChannel.Online, days: 14).Reason.ShouldBe(SlotUnavailableReason.BeyondHorizon);
        On("08:00", SlotChannel.Clinic, days: 14).Reason.ShouldBe(SlotUnavailableReason.BeyondHorizon);
    }

    [Fact]
    public void A_Booking_Outside_The_New_Hours_Still_Counts()
    {
        // The session had a booking at 09:00 and was then moved to the afternoon. Three places.
        var request = Request(Session("14:00", "15:30"), channel: SlotChannel.Clinic) with
        {
            Bookings = [Booking(Monday, "09:00", "09:30"), Untimed(Monday)]
        };

        request.SlotsOn(Monday).Available().ShouldBe(["14:00", "14:30", "15:00"]);

        var full = request with { Bookings = [.. request.Bookings, Untimed(Monday)] };
        full.SlotsOn(Monday).ShouldAllBe(s => s.Reason == SlotUnavailableReason.Full);
    }

    [Theory]
    [InlineData(ScheduleMode.DailyCapacity, SlotChannel.Online)]
    [InlineData(ScheduleMode.DailyCapacity, SlotChannel.Clinic)]
    [InlineData(ScheduleMode.Hybrid, SlotChannel.Online)]
    [InlineData(ScheduleMode.Hybrid, SlotChannel.Clinic)]
    public void More_Bookings_Than_A_Reduced_Capacity_Leave_No_Room(ScheduleMode mode, SlotChannel channel)
    {
        var request = Request(Session("09:00", "11:00", mode: mode, capacity: 2), channel: channel) with
        {
            Bookings = [.. Enumerable.Range(0, 5).Select(_ => Untimed(Monday))]
        };

        var slots = request.SlotsOn(Monday);

        slots.ShouldNotBeEmpty();
        slots.ShouldAllBe(s => s.Reason == SlotUnavailableReason.Full);
    }

    [Fact]
    public void A_Walk_In_Has_The_Same_Limit_As_The_Places()
    {
        // Spring: 15 places, not 18.
        var date = new DateOnly(2027, 4, 29);
        var request = Request(Session("20:00", "02:00", 20, day: DayOfWeek.Thursday), 20, channel: SlotChannel.Clinic)
            with
            {
                NowUtc = Utc(date, "12:00"),
                Bookings = [.. Enumerable.Range(0, 14).Select(_ => Untimed(date))]
            };

        var walkIn = SlotCalculator.GetSlot(request, 1, date, null);
        walkIn.IsAvailable.ShouldBeTrue();
        walkIn.StartUtc.ShouldBeNull();

        var full = request with { Bookings = [.. request.Bookings, Untimed(date)] };
        SlotCalculator.GetSlot(full, 1, date, null).Reason.ShouldBe(SlotUnavailableReason.Full);
    }

    [Fact]
    public void A_Walk_In_Is_For_The_Clinic_And_Respects_Cancellation_And_Leave()
    {
        var request = Request(Session("09:00", "11:00", mode: ScheduleMode.Hybrid, capacity: 2, reserved: 1),
            channel: SlotChannel.Clinic);
        Slot WalkIn(SlotRequest r) => SlotCalculator.GetSlot(r, 1, Monday, null);

        WalkIn(request).IsAvailable.ShouldBeTrue();
        WalkIn(request).UsesReservedSlot.ShouldBeTrue();
        WalkIn(request with { Channel = SlotChannel.Online }).ShouldBeNull();
        WalkIn(request with { Exceptions = [new ScheduleException { FromDate = Monday, ToDate = Monday }] })
            .Reason.ShouldBe(SlotUnavailableReason.Away);
        WalkIn(request with
        {
            Exceptions =
            [
                new ScheduleException { FromDate = Monday, ToDate = Monday, StartTime = At("08:00"), EndTime = At("12:00") }
            ]
        }).Reason.ShouldBe(SlotUnavailableReason.Away);
        WalkIn(request with { NowUtc = Utc(Monday, "11:00") }).Reason.ShouldBe(SlotUnavailableReason.Past);
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void Times_Must_Be_Utc(DateTimeKind kind)
    {
        var request = Request(Session("09:00", "11:00"));
        var wrong = DateTime.SpecifyKind(Utc(Monday, "09:00"), kind);
        var booking = Booking(Monday, "09:00", "09:30");

        SlotRequest[] requests =
        [
            request with { NowUtc = wrong },
            request with { Bookings = [booking with { StartUtc = wrong }] },
            request with { Bookings = [booking with { BlockedUntilUtc = wrong }] }
        ];

        foreach (var bad in requests)
        {
            Should.Throw<ArgumentException>(() => SlotCalculator.GetSlots(bad, Monday, Monday));
            Should.Throw<ArgumentException>(() => SlotCalculator.GetSlot(bad, 1, Monday, null));
        }
    }

    [Fact]
    public void An_Absence_Takes_What_It_Touches_Also_Past_Midnight()
    {
        var request = Request(Session("22:00", "02:00"));
        var tuesday = Monday.AddDays(1);
        string[] Free(params AbsencePeriod[] absences)
        {
            return (request with { Absences = absences }).SlotsOn(Monday)
                .Concat((request with { Absences = absences }).SlotsOn(tuesday)).Available();
        }

        Free(new AbsencePeriod(Utc(Monday, "23:15"), Utc(tuesday, "01:00"), [], []))
            .ShouldBe(["22:00", "22:30", "01:00", "01:30"]);
        Free(new AbsencePeriod(Utc(Monday, "20:00"), Utc(tuesday, "23:00"), [BranchId], [])).ShouldBeEmpty();
        Free(new AbsencePeriod(Utc(Monday, "20:00"), Utc(tuesday, "23:00"), [], [1])).ShouldBeEmpty();
        Free(new AbsencePeriod(Utc(Monday, "20:00"), Utc(tuesday, "23:00"), [BranchId + 1], [2])).Length.ShouldBe(8);
    }

    [Theory]
    [InlineData("08:00", "09:00", true)]
    [InlineData("08:00", "09:30", false)]
    [InlineData("10:30", "12:00", false)]
    [InlineData("11:00", "12:00", true)]
    public void An_Absence_Takes_A_Whole_Session_Without_Times(string from, string to, bool isAvailable)
    {
        var request = Request(Session("09:00", "11:00", 0, ScheduleMode.DailyCapacity, capacity: 5)) with
        {
            Absences = [new AbsencePeriod(Utc(Monday, from), Utc(Monday, to), [], [])]
        };

        request.SlotsOn(Monday).Single().IsAvailable.ShouldBe(isAvailable);
    }

    [Fact]
    public void Checking_One_Place_Gives_The_Same_Answer_As_The_List()
    {
        var request = Request(Session("22:00", "01:00", reserved: 1)) with
        {
            Bookings = [Booking(Monday, "22:30", "23:00", sessionId: 9)]
        };

        foreach (var slot in SlotCalculator.GetSlots(request, Monday, Monday.AddDays(1)))
        {
            SlotCalculator.GetSlot(request, 1, slot.SessionDate, slot.StartUtc).ShouldBe(slot);
        }

        SlotCalculator.GetSlot(request, 1, Monday, Utc(Monday, "22:10")).ShouldBeNull();
    }
}
