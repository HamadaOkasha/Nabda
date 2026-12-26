using System;
using System.Threading.Tasks;

namespace Nabda.Locking;

/// <summary>
/// An exclusive named lock that makes requests run one after the other, on all instances of the application.
/// </summary>
public interface IAppLock
{
    /// <summary>
    /// Takes the lock and keeps it until the current transaction commits or rolls back.
    /// Needs an active transactional unit of work.
    /// </summary>
    /// <exception cref="TimeoutException">Another transaction kept the lock for too long.</exception>
    Task AcquireAsync(string name, TimeSpan? timeout = null);
}
