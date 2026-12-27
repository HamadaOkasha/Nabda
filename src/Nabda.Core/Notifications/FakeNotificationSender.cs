using Castle.Core.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <summary>
/// Sends nothing. For development only: <see cref="NotificationSenderSelector"/> refuses it elsewhere.
/// </summary>
public abstract class FakeNotificationSender : INotificationSender
{
    public const string Name = "Fake";

    private readonly DevelopmentInbox _inbox;

    protected FakeNotificationSender(DevelopmentInbox inbox)
    {
        _inbox = inbox;
    }

    public ILogger Logger { get; set; } = NullLogger.Instance;

    public abstract NotificationChannel Channel { get; }

    public string Provider => Name;

    public Task<SendResult> SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        // Neither the text nor the recipient: the text can hold an OTP code.
        Logger.Info($"Fake {Channel} provider: nothing was sent ({message.Body.Length} characters).");

        _inbox.Add(Channel, message);

        return Task.FromResult(new SendResult($"fake-{Guid.NewGuid():N}", 0));
    }
}

public class FakeSmsSender : FakeNotificationSender
{
    public FakeSmsSender(DevelopmentInbox inbox)
        : base(inbox)
    {
    }

    public override NotificationChannel Channel => NotificationChannel.Sms;
}

public class FakeWhatsAppSender : FakeNotificationSender
{
    public FakeWhatsAppSender(DevelopmentInbox inbox)
        : base(inbox)
    {
    }

    public override NotificationChannel Channel => NotificationChannel.WhatsApp;
}

public class FakeEmailSender : FakeNotificationSender
{
    public FakeEmailSender(DevelopmentInbox inbox)
        : base(inbox)
    {
    }

    public override NotificationChannel Channel => NotificationChannel.Email;
}
