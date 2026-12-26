using Nabda.Outbox;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <param name="Recipient">A phone number or an email address.</param>
/// <param name="Language">The language of the recipient, such as "ar".</param>
/// <param name="Values">The values of the template placeholders.</param>
public record Notification(
    NotificationChannel Channel,
    string Recipient,
    string Language,
    IReadOnlyDictionary<string, string> Values);

/// <summary>
/// Sends one notification for an outbox message, from the template of its event type. However often the
/// message is handled, it is sent once: see <see cref="NotificationManager"/> for the exception.
/// </summary>
public abstract class NotificationOutboxHandler : IOutboxHandler
{
    private readonly NotificationManager _notifications;

    protected NotificationOutboxHandler(NotificationManager notifications)
    {
        _notifications = notifications;
    }

    public abstract string EventType { get; }

    /// <summary>Loads what the IDs in the payload refer to.</summary>
    protected abstract Task<Notification> CreateNotificationAsync(string payloadJson, CancellationToken cancellationToken);

    public async Task HandleAsync(long messageId, string payloadJson, CancellationToken cancellationToken)
    {
        var notification = await CreateNotificationAsync(payloadJson, cancellationToken);
        // Before rendering: a template changed since the send must not fail a repeat.
        if (await _notifications.WasSentAsync(messageId, notification.Channel))
        {
            return;
        }

        var (subject, body) = await _notifications.RenderAsync(
            EventType, notification.Channel, notification.Language, notification.Values);

        await _notifications.SendAsync(
            notification.Channel, notification.Recipient, subject, body, messageId, cancellationToken);
    }
}
