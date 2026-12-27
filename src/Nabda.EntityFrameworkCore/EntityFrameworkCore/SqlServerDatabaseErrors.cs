using Abp.Dependency;
using Microsoft.Data.SqlClient;
using Nabda.Bookings;
using Nabda.Locking;
using System;

namespace Nabda.EntityFrameworkCore;

public class SqlServerDatabaseErrors : IDatabaseErrors, ITransientDependency
{
    private const int Deadlock = 1205;
    private const int DuplicateInUniqueIndex = 2601;
    private const int DuplicateInUniqueConstraint = 2627;

    public bool IsDeadlock(Exception exception)
    {
        return Find(exception, e => e is AppLockDeadlockException || e is SqlException { Number: Deadlock });
    }

    public bool IsDuplicate(Exception exception, string indexName)
    {
        return Find(exception, e =>
            e is SqlException { Number: DuplicateInUniqueIndex or DuplicateInUniqueConstraint } sql &&
            sql.Message.Contains("'" + indexName + "'", StringComparison.Ordinal));
    }

    /// <summary>EF and ABP wrap what SQL Server reports.</summary>
    private static bool Find(Exception exception, Func<Exception, bool> matches)
    {
        for (var e = exception; e != null; e = e.InnerException)
        {
            if (matches(e))
            {
                return true;
            }
        }

        return false;
    }
}
