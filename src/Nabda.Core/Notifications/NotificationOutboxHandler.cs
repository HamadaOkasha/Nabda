using Nabda.Outbox;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <param name="Channel">WhatsApp sends by SMS if WhatsApp fails. Its text is that of the SMS template.</param>
/// <param name="Recipient">A phone number or an email address.</param>
/// <param name="Language">The language of the recipient, such as "ar".</param>
/// <param name="Values">The values of the template placeholders.</param>
/// <param name="TenantId">The clinic the message is for.</param>
public record Notification(
    NotificationChannel Channel,
    string Recipient,
    string Language,
    IReadOnlyDictionary<string, string> Values,
    int? TenantId = null);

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
        var toPhone = notification.Channel == NotificationChannel.WhatsApp;
        if (toPhone
                ? await _notifications.WasSentToPhoneAsync(messageId)
                : await _notifications.WasSentAsync(messageId, notification.Channel))
        {
            return;
        }

        // The WhatsApp text is approved at the provider, so only the SMS text is kept here.
        var (subject, body, values) = await _notifications.RenderAsync(
            EventType,
            toPhone ? NotificationChannel.Sms : notification.Channel,
            notification.Language,
            notification.Values);

        if (toPhone)
        {
            await _notifications.SendToPhoneAsync(
                notification.Recipient,
                body,
                new MessageTemplate(EventType, notification.Language, values),
                messageId,
                cancellationToken,
                notification.TenantId);
        }
        else
        {
            await _notifications.SendAsync(
                notification.Channel, notification.Recipient, subject, body, messageId, cancellationToken,
                tenantId: notification.TenantId);
        }
    }
}
