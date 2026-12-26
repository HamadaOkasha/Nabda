using Abp.Dependency;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <param name="Recipient">A phone number as +201xxxxxxxxx, or an email address.</param>
/// <param name="Subject">For email only.</param>
/// <param name="Key">
/// The same for every attempt to send one outbox message in one channel, so that a repeat can be recognised.
/// Null for notifications sent without the outbox.
/// </param>
public record NotificationMessage(string Recipient, string Subject, string Body, string Key = null);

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
