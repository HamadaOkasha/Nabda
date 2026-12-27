using Abp.Dependency;
using System.Collections.Generic;

namespace Nabda.Notifications;

/// <param name="Channel">The name of the channel, such as "WhatsApp".</param>
public record InboxMessage(
    string Channel,
    string Recipient,
    string Subject,
    string Body,
    string Key,
    MessageTemplate Template);

/// <summary>
/// The last messages given to the fake providers, so that a developer can read an OTP code. Kept in memory
/// only. The fake providers work only in Development, so it stays empty elsewhere.
/// </summary>
public class DevelopmentInbox : ISingletonDependency
{
    public const int Capacity = 20;

    private readonly Queue<InboxMessage> _messages = new();

    public void Add(NotificationChannel channel, NotificationMessage message)
    {
        lock (_messages)
        {
            _messages.Enqueue(new InboxMessage(
                channel.ToString(), message.Recipient, message.Subject, message.Body, message.Key, message.Template));
            if (_messages.Count > Capacity)
            {
                _messages.Dequeue();
            }
        }
    }

    /// <returns>The oldest first.</returns>
    public InboxMessage[] GetAll()
    {
        lock (_messages)
        {
            return _messages.ToArray();
        }
    }
}
