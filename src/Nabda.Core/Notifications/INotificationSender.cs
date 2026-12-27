using Abp.Dependency;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <param name="Recipient">A phone number as +201xxxxxxxxx, or an email address.</param>
/// <param name="Subject">For email only.</param>
/// <param name="Key">
/// The same for every attempt to send one outbox message in one channel, so that a repeat can be recognised.
/// Null for notifications sent without the outbox.
/// </param>
/// <param name="Template">
/// For a WhatsApp message, which does not take free text. Null for the other channels.
/// </param>
public record NotificationMessage(
    string Recipient,
    string Subject,
    string Body,
    string Key = null,
    MessageTemplate Template = null);

/// <summary>What to fill in a template that the provider has approved.</summary>
/// <param name="Name">The event type. The sender maps it to the approved name.</param>
/// <param name="Language">The language of the recipient, such as "ar".</param>
/// <param name="Values">In the order they appear in the text.</param>
public record MessageTemplate(string Name, string Language, IReadOnlyList<TemplateValue> Values);

public record TemplateValue(string Name, string Value);

/// <param name="Cost">What the provider charged, if it says.</param>
public record SendResult(string ProviderMessageId, decimal? Cost);

/// <summary>
/// A provider of one channel. Classes that implement this are registered automatically, and
/// <c>Notifications:{Channel}:Provider</c> in the configuration picks one by its <see cref="Provider"/> name.
/// </summary>
public interface INotificationSender : ISingletonDependency
{
    NotificationChannel Channel { get; }

    string Provider { get; }

    /// <summary>Called at startup on the configured provider. Throws if a setting it needs is missing.</summary>
    void EnsureConfigured()
    {
    }

    /// <summary>
    /// Returns once the provider has accepted the message, and throws otherwise. Must stop when the token
    /// is cancelled, and must not log the recipient or the text.
    /// </summary>
    Task<SendResult> SendAsync(NotificationMessage message, CancellationToken cancellationToken);
}
