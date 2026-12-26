using Nabda.Scheduling;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using static Nabda.Tests.Scheduling.ScheduleTestData;

namespace Nabda.Tests.Scheduling;

public class SlotCalculatorRandom_Tests
{
    [Fact]
    public void Places_Accepted_One_After_Another_Never_Overlap()
    {
        var random = new Random(20270301);
        var accepted = 0;
        var online = 0;

        for (var round = 0; round < 60; round++)
        {
            // Weeks around both daylight saving changes and an ordinary one.
            var from = new[] { Monday, new DateOnly(2027, 4, 26), new DateOnly(2027, 10, 25) }[round % 3];

            // Sessions of the two branches may overlap here, so that bookings must protect each other.
            var sessions = Enumerable.Range(1, 6).Select(id => RandomSession(random, id)).ToList();
            var services = Enumerable.Range(1, 3)
                .Select(id => new SlotService(id, 5 * random.Next(1, 19), 5 * random.Next(0, 5), true, true, [1, 2]))
                .ToList();
            var bookings = new List<(SlotBooking Booking, SlotChannel Channel)>();

            for (var attempt = 0; attempt < 120; attempt++)
            {
                var request = new SlotRequest
                {
                    Branch = new SlotBranch(random.Next(1, 3), true, true),
                    Service = services[random.Next(services.Count)],
                    Sessions = sessions,
                    Bookings = bookings.Select(b => b.Booking).ToList(),
                    NowUtc = Utc(from.AddDays(-2), "12:00"),
                    Channel = random.Next(4) == 0 ? SlotChannel.Clinic : SlotChannel.Online
                };

                var free = SlotCalculator.GetSlots(request, from, from.AddDays(7)).Where(s => s.IsAvailable).ToList();
                if (free.Count == 0)
                {
                    continue;
                }

                var slot = free[random.Next(free.Count)];
                SlotCalculator.GetSlot(request, slot.ScheduleSessionId, slot.SessionDate, slot.StartUtc).ShouldBe(slot);

                bookings.Add((
                    new SlotBooking(slot.ScheduleSessionId, slot.SessionDate, slot.StartUtc, slot.BlockedUntilUtc, slot.UsesReservedSlot),
                    request.Channel));
            }

            var timed = bookings.Select(b => b.Booking).Where(b => b.StartUtc != null).OrderBy(b => b.StartUtc).ToList();
            for (var i = 1; i < timed.Count; i++)
            {
                timed[i].StartUtc.Value.ShouldBeGreaterThanOrEqualTo(timed[i - 1].BlockedUntilUtc.Value, $"round {round}");
            }

            foreach (var group in bookings.GroupBy(b => (b.Booking.ScheduleSessionId, b.Booking.SessionDate)))
            {
                var session = sessions.Single(s => s.Id == group.Key.ScheduleSessionId);
                var limit = session.Capacity ?? session.GetPlaceOffsets().Count;

                group.Count().ShouldBeLessThanOrEqualTo(limit, $"round {round}");
                group.Count(b => b.Channel == SlotChannel.Online)
                    .ShouldBeLessThanOrEqualTo(limit - session.ClinicReservedSlots, $"round {round}");
            }

            accepted += bookings.Count;
            online += bookings.Count(b => b.Channel == SlotChannel.Online);
        }

        // Guards against a calculator that offers nothing.
        accepted.ShouldBeGreaterThan(1000);
        online.ShouldBeGreaterThan(500);
    }

    private static ScheduleSession RandomSession(Random random, int id)
    {
        var start = new TimeOnly(random.Next(0, 24), 15 * random.Next(0, 4));
        var mode = (ScheduleMode)random.Next(0, 3);
        var session = Session(
            "00:00",
            "01:00",
            slot: 5 * random.Next(2, 9),
            mode: mode,
            capacity: mode == ScheduleMode.Duration ? null : random.Next(3, 12),
            reserved: random.Next(0, 3),
            day: (DayOfWeek)random.Next(0, 7),
            id: id,
            branchId: 1 + id % 2);
        session.StartTime = start;
        session.EndTime = start.AddMinutes(30 * random.Next(4, 14));
        return session;
    }
}
