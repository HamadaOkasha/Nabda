using System;

namespace Nabda.Locking;

/// <summary>Waiting for the lock would never end, and this transaction was chosen to give up.</summary>
public class AppLockDeadlockException : Exception
{
    public AppLockDeadlockException(string message)
        : base(message)
    {
    }
}
