using System;

namespace Nabda.Bookings;

/// <summary>What the database meant by an exception.</summary>
public interface IDatabaseErrors
{
    /// <summary>The transaction was chosen to lose a deadlock, and can be repeated.</summary>
    bool IsDeadlock(Exception exception);

    bool IsDuplicate(Exception exception, string indexName);
}
