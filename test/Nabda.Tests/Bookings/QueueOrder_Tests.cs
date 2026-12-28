using Nabda.Queue;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Nabda.Tests.Bookings;

public class QueueOrder_Tests
{
    private readonly List<QueuedPatient> _queue = new();

    [Fact]
    public void Appointments_Should_Go_By_Their_Time_And_Before_Walk_Ins_Once_It_Has_Come()
    {
        Add("walk-in", arrives: 9_30);
        Add("ten thirty", arrives: 9_40, start: 10_30);
        Add("ten", arrives: 9_50, start: 10_00);

        Order(10_00).ShouldBe("ten, walk-in, ten thirty");
        Order(10_30).ShouldBe("ten, ten thirty, walk-in");
    }

    [Fact]
    public void Someone_Late_Should_Go_By_Their_Arrival()
    {
        Add("late", arrives: 10_16, start: 10_00);
        Add("almost", arrives: 10_30, start: 10_15);
        Add("no times", arrives: 10_17);
        Add("walk-in", arrives: 9_00, isWalkIn: true);
        Add("ten", arrives: 10_15, start: 10_00);
        // Booked in a session without times
        _queue[2] = _queue[2] with { IsWalkIn = false };

        Order(11_00).ShouldBe("ten, almost, late, no times, walk-in");
    }

    [Fact]
    public void An_Urgent_Patient_Should_Be_First()
    {
        Add("ten", arrives: 9_50, start: 10_00);
        Add("urgent", arrives: 10_05).IsUrgent = true;

        Order(10_10).ShouldBe("urgent, ten");
    }

    [Fact]
    public void Someone_Who_Did_Not_Answer_Should_Be_Called_Again_After_Two_Others()
    {
        var skipped = Add("skipped", arrives: 9_30, start: 9_45);
        (skipped.Status, skipped.CalledTime, skipped.SkippedTime) = (QueueStatus.Skipped, At(9_45), At(9_46));
        var ten = Add("ten", arrives: 9_50, start: 10_00);
        var second = Add("second", arrives: 9_50, start: 10_15);
        Add("third", arrives: 9_50, start: 10_30);

        Order(11_00).ShouldBe("ten, second, third, skipped");
        (ten.Status, ten.CalledTime) = (QueueStatus.Completed, At(10_00));
        Order(11_00).ShouldBe("second, third, skipped");
        (second.Status, second.CalledTime) = (QueueStatus.InConsultation, At(10_15));
        Order(11_00).ShouldBe("skipped, third");
    }

    private QueueEntry Add(string name, int arrives, int? start = null, bool isWalkIn = false)
    {
        var entry = new QueueEntry
        {
            Id = _queue.Count + 1, QueueNumber = _queue.Count + 1, CheckInTime = At(arrives), UrgentReason = name
        };
        _queue.Add(new QueuedPatient(entry, isWalkIn || start == null, start == null ? null : At(start.Value)));

        return entry;
    }

    private string Order(int now)
    {
        return string.Join(", ", QueueOrder.GetWaiting(_queue, 15, At(now)).Select(p => p.Entry.UrgentReason));
    }

    /// <param name="time">Hours and minutes, such as 10_30.</param>
    private static DateTime At(int time)
    {
        return new DateTime(2030, 1, 7, time / 100, time % 100, 0, DateTimeKind.Utc);
    }
}
