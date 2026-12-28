using System;

namespace Nabda.Bookings;

/// <summary>What the database meant by an exception.</summary>
public interface IDatabaseErrors
{
    /// <summary>The transaction was chosen to lose a deadlock, and can be repeated.</summary>
    bool IsDeadlock(Exception exception);

    /// <summary>It lost against another request or took too long. The same may work a moment later.</summary>
    bool IsTemporary(Exception exception);

    bool IsDuplicate(Exception exception, string indexName);
}
