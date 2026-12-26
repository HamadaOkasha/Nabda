using Abp.Dependency;
using System.Collections.Generic;

namespace Nabda.Notifications;

/// <summary>
/// The last messages given to the fake providers, so that a developer can read an OTP code. Kept in memory
/// only. The fake providers work only in Development, so it stays empty elsewhere.
/// </summary>
public class DevelopmentInbox : ISingletonDependency
{
    public const int Capacity = 20;

    private readonly Queue<NotificationMessage> _messages = new();

    public void Add(NotificationMessage message)
    {
        lock (_messages)
        {
            _messages.Enqueue(message);
            if (_messages.Count > Capacity)
            {
                _messages.Dequeue();
            }
        }
    }

    /// <returns>The oldest first.</returns>
    public NotificationMessage[] GetAll()
    {
        lock (_messages)
        {
            return _messages.ToArray();
        }
    }
}
