using Microsoft.EntityFrameworkCore.Diagnostics;
using Nabda.Locking;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.SqlTests;

/// <summary>
/// Makes queries of one table lose a deadlock, which cannot be provoked in a read. The tests of this project run one
/// after the other.
/// </summary>
public class TestDeadlocks : DbCommandInterceptor
{
    public static TestDeadlocks Instance { get; } = new();

    public string Table { get; set; }

    /// <summary>How many more queries of <see cref="Table"/> fail.</summary>
    public int Remaining { get; set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (Remaining > 0 && command.CommandText.Contains($"[{Table}]"))
        {
            Remaining--;
            throw new AppLockDeadlockException("test");
        }

        return ValueTask.FromResult(result);
    }
}
