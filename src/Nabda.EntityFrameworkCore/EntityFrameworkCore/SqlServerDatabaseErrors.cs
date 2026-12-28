using Abp.Dependency;
using Abp.Domain.Uow;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Locking;
using System;
using System.Linq;

namespace Nabda.EntityFrameworkCore;

public class SqlServerDatabaseErrors : IDatabaseErrors, ITransientDependency
{
    private const int Deadlock = 1205;
    // A timeout, one of a lock, and a server that cannot be reached
    private static readonly int[] Temporary = { -2, 1222, -1, 2, 53, 233 };

    private const int DuplicateInUniqueIndex = 2601;
    private const int DuplicateInUniqueConstraint = 2627;

    public bool IsDeadlock(Exception exception)
    {
        return Find(exception, e => e is AppLockDeadlockException || e is SqlException { Number: Deadlock });
    }

    public bool IsTemporary(Exception exception)
    {
        return IsDeadlock(exception) || Find(exception, e =>
            e is TimeoutException or DbUpdateConcurrencyException or AbpDbConcurrencyException ||
            e is SqlException sql && Temporary.Contains(sql.Number));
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
