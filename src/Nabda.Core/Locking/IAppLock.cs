using System;
using System.Threading.Tasks;

namespace Nabda.Locking;

/// <summary>
/// A named lock that makes requests wait for each other, on all instances of the application. Holders of the shared mode
/// run together; the exclusive mode runs alone.
/// </summary>
/// <remarks>
/// One transaction must never go from a shared to an exclusive lock on the same name: two transactions doing that wait
/// for each other. Take the exclusive mode first.
/// </remarks>
public interface IAppLock
{
    /// <summary>
    /// Takes the lock and keeps it until the current transaction commits or rolls back.
    /// Needs an active transactional unit of work.
    /// </summary>
    /// <exception cref="TimeoutException">Another transaction kept the lock for too long.</exception>
    /// <exception cref="AppLockDeadlockException">The holder waits for this transaction.</exception>
    Task AcquireAsync(string name, TimeSpan? timeout = null);

    /// <summary>
    /// Like <see cref="AcquireAsync"/>, but shared: it waits only for an exclusive holder of the same name, and keeps
    /// exclusive requests waiting.
    /// </summary>
    /// <exception cref="TimeoutException">Another transaction kept the lock for too long.</exception>
    Task AcquireSharedAsync(string name, TimeSpan? timeout = null);
}
