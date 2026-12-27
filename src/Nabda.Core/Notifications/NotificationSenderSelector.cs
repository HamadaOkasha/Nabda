using Abp;
using Abp.Dependency;
using System;
using System.Linq;

namespace Nabda.Notifications;

/// <summary>
/// Picks the configured provider of a channel.
/// </summary>
public class NotificationSenderSelector : ITransientDependency
{
    private readonly IIocManager _iocManager;
    private readonly NotificationSettings _settings;

    public NotificationSenderSelector(IIocManager iocManager, NotificationSettings settings)
    {
        _iocManager = iocManager;
        _settings = settings;
    }

    /// <summary>Run at startup, so that a wrong configuration does not wait for the first message.</summary>
    public void EnsureConfigured()
    {
        Get(NotificationChannel.Sms).EnsureConfigured();
        Get(NotificationChannel.Email).EnsureConfigured();
        Get(NotificationChannel.WhatsApp).EnsureConfigured();
    }

    /// <returns>False if the configuration turns the channel off.</returns>
    public bool IsEnabled(NotificationChannel channel)
    {
        return Get(channel).Provider != DisabledNotificationSender.Name;
    }

    public INotificationSender Get(NotificationChannel channel)
    {
        var name = channel switch
        {
            NotificationChannel.Sms => _settings.SmsProvider,
            NotificationChannel.Email => _settings.EmailProvider,
            NotificationChannel.WhatsApp => _settings.WhatsAppProvider,
            _ => throw new NotSupportedException($"The {channel} channel is not supported.")
        };
        var key = $"Notifications:{channel}:Provider";

        if (string.IsNullOrWhiteSpace(name))
        {
            name = _settings.IsDevelopment
                ? FakeNotificationSender.Name
                : throw new AbpInitializationException(
                    $"Configuration value '{key}' is missing. " +
                    $"Set it with the environment variable '{key.Replace(":", "__")}'.");
        }

        if (!_settings.IsDevelopment && name.Equals(FakeNotificationSender.Name, StringComparison.OrdinalIgnoreCase))
        {
            throw new AbpInitializationException(
                $"Configuration value '{key}' is the fake provider, which works only in Development.");
        }

        // By class, because ABP registers a sender under the interface only if their names match.
        var senders = _iocManager.IocContainer.Kernel.GetAssignableHandlers(typeof(INotificationSender))
            .Select(component => (INotificationSender)_iocManager.Resolve(component.ComponentModel.Implementation))
            .Where(sender => sender.Channel == channel)
            .ToList();

        return senders.SingleOrDefault(s => s.Provider.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new AbpInitializationException(
                $"Configuration value '{key}' names an unknown provider. " +
                $"Known providers: {string.Join(", ", senders.Select(s => s.Provider))}.");
    }
}
