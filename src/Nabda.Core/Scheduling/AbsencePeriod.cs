using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Scheduling;

/// <summary>From one moment to another without the doctor, unlike a leave, whose times repeat on each date.</summary>
/// <param name="BranchIds">With <paramref name="SessionIds"/> what it is about. If both are empty, everything.</param>
public record AbsencePeriod(
    DateTime FromUtc, DateTime ToUtc, IReadOnlyCollection<int> BranchIds, IReadOnlyCollection<int> SessionIds)
{
    public bool AppliesTo(int branchId, int sessionId)
    {
        return BranchIds.Count == 0 && SessionIds.Count == 0 ||
               BranchIds.Contains(branchId) || SessionIds.Contains(sessionId);
    }

    public bool Overlaps(DateTime fromUtc, DateTime toUtc) => FromUtc < toUtc && fromUtc < ToUtc;

    /// <summary>Whether it takes any part of the session that starts on this date.</summary>
    public bool Overlaps(ScheduleSession session, DateOnly date)
    {
        return Overlaps(
            EgyptTime.ToUtcBoundary(date.ToDateTime(session?.StartTime ?? TimeOnly.MinValue)),
            ScheduleSession.GetEndUtc(session, date));
    }
}
