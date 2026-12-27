using Castle.Core.Logging;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <summary>
/// For a deployment that does not use a channel yet. It has to be chosen in the configuration, and
/// every send fails.
/// </summary>
public abstract class DisabledNotificationSender : INotificationSender
{
    public const string Name = "Disabled";

    public ILogger Logger { get; set; } = NullLogger.Instance;

    public abstract NotificationChannel Channel { get; }

    public string Provider => Name;

    public void EnsureConfigured()
    {
        Logger.Warn($"The {Channel} channel is disabled: every {Channel} message will fail.");
    }

    public Task<SendResult> SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        throw new NotificationException(
            $"The {Channel} channel is disabled by 'Notifications:{Channel}:Provider'.");
    }
}

public class DisabledSmsSender : DisabledNotificationSender
{
    public override NotificationChannel Channel => NotificationChannel.Sms;
}

public class DisabledWhatsAppSender : DisabledNotificationSender
{
    public override NotificationChannel Channel => NotificationChannel.WhatsApp;
}

public class DisabledEmailSender : DisabledNotificationSender
{
    public override NotificationChannel Channel => NotificationChannel.Email;
}
