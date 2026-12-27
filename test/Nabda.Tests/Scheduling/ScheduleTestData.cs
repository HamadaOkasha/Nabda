using Nabda.Scheduling;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Tests.Scheduling;

internal static class ScheduleTestData
{
    public const int BranchId = 1;
    public const int ServiceId = 100;

    public static readonly DateOnly Monday = new(2027, 3, 1);

    public static TimeOnly At(string time) => TimeOnly.Parse(time, System.Globalization.CultureInfo.InvariantCulture);

    public static DateTime Utc(DateOnly date, string time) => EgyptTime.ToUtc(date.ToDateTime(At(time))).Value;

    public static ScheduleSession Session(
        string start,
        string end,
        int slot = 30,
        ScheduleMode mode = ScheduleMode.Duration,
        int? capacity = null,
        int reserved = 0,
        DayOfWeek day = DayOfWeek.Monday,
        int id = 1,
        int branchId = BranchId,
        params (string Start, string End)[] breaks)
    {
        return new ScheduleSession
        {
            Id = id,
            BranchId = branchId,
            DayOfWeek = day,
            StartTime = At(start),
            EndTime = At(end),
            Mode = mode,
            SlotMinutes = slot,
            Capacity = capacity,
            ClinicReservedSlots = reserved,
            OnlineBookingEnabled = true,
            ValidFrom = new DateOnly(2027, 1, 1),
            Breaks = breaks.Select(b => new ScheduleBreak { StartTime = At(b.Start), EndTime = At(b.End) }).ToList()
        };
    }

    public static SlotRequest Request(
        ScheduleSession session,
        int duration = 30,
        int buffer = 0,
        SlotChannel channel = SlotChannel.Online)
    {
        return new SlotRequest
        {
            Branch = new SlotBranch(BranchId, true, true),
            Service = new SlotService(ServiceId, duration, buffer, true, true, [BranchId]),
            Sessions = [session],
            NowUtc = new DateTime(2027, 2, 25, 10, 0, 0, DateTimeKind.Utc),
            Channel = channel
        };
    }

    public static SlotBooking Booking(DateOnly date, string start, string blockedUntil, int sessionId = 1)
    {
        return new SlotBooking(sessionId, date, Utc(date, start), Utc(date, blockedUntil), false);
    }

    public static SlotBooking Untimed(DateOnly date, bool reserved = false, int sessionId = 1)
    {
        return new SlotBooking(sessionId, date, null, null, reserved);
    }

    public static IReadOnlyList<Slot> SlotsOn(this SlotRequest request, DateOnly date)
    {
        return SlotCalculator.GetSlots(request, date, date);
    }

    public static Slot At(this IReadOnlyList<Slot> slots, string time) => slots.Single(s => s.StartTime == At(time));

    public static string[] Times(this IEnumerable<Slot> slots) => slots.Select(s => s.StartTime.Value.ToString("HH:mm")).ToArray();

    public static string[] Available(this IEnumerable<Slot> slots) => slots.Where(s => s.IsAvailable).Times();
}
