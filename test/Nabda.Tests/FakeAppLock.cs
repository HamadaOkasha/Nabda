using Nabda.Locking;
using System;
using System.Threading.Tasks;

namespace Nabda.Tests;

/// <summary>The in-memory database has no locks. Tests that depend on locking are in Nabda.SqlTests.</summary>
public class FakeAppLock : IAppLock
{
    public Task AcquireAsync(string name, TimeSpan? timeout = null)
    {
        return Task.CompletedTask;
    }

    public Task AcquireSharedAsync(string name, TimeSpan? timeout = null)
    {
        return Task.CompletedTask;
    }
}
