using System.Collections.Generic;

namespace Nabda.Bookings;

/// <summary>
/// The outcome of a change that stops new bookings. It is saved only if it affects no appointment, or if the caller
/// confirmed how many it affects.
/// </summary>
public record ChangeResult(bool Saved, IReadOnlyList<long> AffectedAppointmentIds)
{
    public static ChangeResult For(IReadOnlyList<long> affected, int confirmedCount)
    {
        return new ChangeResult(affected.Count == 0 || affected.Count == confirmedCount, affected);
    }
}
