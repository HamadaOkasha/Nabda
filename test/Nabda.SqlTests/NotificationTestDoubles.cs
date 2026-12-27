using Abp.Dependency;
using Castle.Core.Logging;
using Nabda.Notifications;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.SqlTests;

/// <summary>What the test SMS provider does, and what it was asked to send.</summary>
public class SmsScript : ISingletonDependency
{
    public ConcurrentQueue<NotificationMessage> Sent { get; } = new();

    public Func<NotificationMessage, CancellationToken, Task> OnSend { get; set; }

    public void Reset()
    {
        Sent.Clear();
        OnSend = null;
    }
}

/// <summary>The same for the test WhatsApp provider.</summary>
public class WhatsAppScript : SmsScript
{
}

public class ScriptedSmsSender : INotificationSender
{
    private readonly SmsScript _script;

    public ScriptedSmsSender(SmsScript script)
    {
        _script = script;
    }

    public virtual NotificationChannel Channel => NotificationChannel.Sms;

    public string Provider => "Scripted";

    public async Task<SendResult> SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        if (_script.OnSend != null)
        {
            await _script.OnSend(message, cancellationToken);
        }

        _script.Sent.Enqueue(message);

        return new SendResult("provider-id", 0.25m);
    }
}

public class ScriptedWhatsAppSender : ScriptedSmsSender
{
    public ScriptedWhatsAppSender(WhatsAppScript script)
        : base(script)
    {
    }

    public override NotificationChannel Channel => NotificationChannel.WhatsApp;
}

/// <summary>A message to a phone, by WhatsApp with SMS as the backup.</summary>
public class TestPhoneNotificationHandler : NotificationOutboxHandler
{
    public const string Type = "TestPhoneNotification";

    public TestPhoneNotificationHandler(NotificationManager notifications)
        : base(notifications)
    {
    }

    public override string EventType => Type;

    protected override Task<Notification> CreateNotificationAsync(string payloadJson, CancellationToken cancellationToken)
    {
        return Task.FromResult(new Notification(
            NotificationChannel.WhatsApp,
            TestNotificationHandler.Phone,
            "en",
            new System.Collections.Generic.Dictionary<string, string> { ["Value"] = TestNotificationHandler.Secret },
            7));
    }
}

public class TestNotificationHandler : NotificationOutboxHandler
{
    public const string Type = "TestNotification";
    public const string Phone = "010 1234 5678";
    public const string Secret = "Secret-481516";

    public TestNotificationHandler(NotificationManager notifications)
        : base(notifications)
    {
    }

    public override string EventType => Type;

    protected override Task<Notification> CreateNotificationAsync(string payloadJson, CancellationToken cancellationToken)
    {
        return Task.FromResult(new Notification(
            NotificationChannel.Sms,
            Phone,
            "en",
            new System.Collections.Generic.Dictionary<string, string> { ["Value"] = Secret }));
    }
}

/// <summary>Keeps every log line of the application, at all levels.</summary>
public class RecordingLogger : LevelFilteredLogger
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public RecordingLogger()
        : base(LoggerLevel.Debug)
    {
    }

    public override ILogger CreateChildLogger(string loggerName) => this;

    protected override void Log(LoggerLevel loggerLevel, string loggerName, string message, Exception exception)
    {
        Lines.Enqueue($"{loggerLevel} {message} {exception}");
    }
}
