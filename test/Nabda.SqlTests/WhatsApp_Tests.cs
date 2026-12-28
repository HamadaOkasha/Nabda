using Abp.Auditing;
using Abp.EntityFrameworkCore;
using Abp.Localization;
using Abp.Timing;
using Castle.Core.Logging;
using Microsoft.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using Nabda.Notifications;
using Nabda.Otp;
using Nabda.Outbox;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>WhatsApp with SMS as the backup, for codes and for outbox messages.</summary>
public class WhatsApp_Tests : NabdaSqlTestBase, IAsyncLifetime
{
    private const string Phone = "01012345678";
    private const string Normalized = "+201012345678";
    private const int Clinic = 7;

    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    private readonly SmsScript _sms;
    private readonly WhatsAppScript _whatsApp;
    private readonly NotificationSettings _settings;
    private readonly RecordingLogger _logger;
    private readonly RecordingOtpAlert _alert;
    private readonly ManualClockProvider _clock = new();
    private IClockProvider _previousClock;

    public WhatsApp_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        _sms = Resolve<SmsScript>();
        _whatsApp = Resolve<WhatsAppScript>();
        _settings = Resolve<NotificationSettings>();
        _logger = (RecordingLogger)Resolve<ILogger>();
        _alert = (RecordingOtpAlert)Resolve<IOtpAlert>();
    }

    public async Task InitializeAsync()
    {
        _previousClock = Clock.Provider;
        _clock.Now = NextTestDay();
        Clock.Provider = _clock;
        _sms.Reset();
        _whatsApp.Reset();
        _settings.WhatsAppProvider = "Scripted";
        _logger.Lines.Clear();
        _alert.Failure = null;
        _alert.HalfUsed.Clear();
        ((TestClientInfoProvider)Resolve<IClientInfoProvider>()).ClientIpAddress = "198.51.100.2";

        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            await context.OtpCodes.ExecuteDeleteAsync();
            await context.OutboxMessages.ExecuteDeleteAsync();
            await context.NotificationLogs.ExecuteDeleteAsync();
            await context.NotificationTemplates.ExecuteDeleteAsync();
            context.NotificationTemplates.Add(new NotificationTemplate
            {
                EventType = TestPhoneNotificationHandler.Type,
                Channel = NotificationChannel.Sms,
                Language = "en",
                Body = "Your value is {Value}"
            });

            // The test database is not seeded, and localization needs a language.
            if (!await context.Languages.AnyAsync(l => l.TenantId == null))
            {
                context.Languages.Add(new ApplicationLanguage(null, "en", "English"));
                context.Languages.Add(new ApplicationLanguage(null, "ar", "Arabic"));
            }

            await context.SaveChangesAsync();
        });
    }

    public Task DisposeAsync()
    {
        Clock.Provider = _previousClock;
        _sms.Reset();
        _whatsApp.Reset();
        _settings.WhatsAppProvider = "Disabled";
        _settings.SmsProvider = "Scripted";
        return Task.CompletedTask;
    }

    [Fact]
    public async Task A_Code_Should_Go_By_WhatsApp_With_Its_Template()
    {
        var result = await RequestAsync();

        result.Status.ShouldBe(OtpRequestStatus.Sent);
        result.Channel.ShouldBe(NotificationChannel.WhatsApp);
        result.CanSendBySms.ShouldBeTrue();
        _sms.Sent.ShouldBeEmpty();
        var message = _whatsApp.Sent.Single();
        message.Template.Name.ShouldBe("Otp");
        message.Template.Values.ShouldBe(new[] { new TemplateValue("Code", CodeIn(message.Body)) });
        var log = (await LogsAsync()).Single();
        log.Channel.ShouldBe(NotificationChannel.WhatsApp);
        log.TenantId.ShouldBe(Clinic);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_WhatsApp_Failure_Should_Send_The_Same_Code_Once_By_Sms(bool timesOut)
    {
        var manager = Resolve<OtpManager>();
        manager.WhatsAppTimeout.ShouldBe(TimeSpan.FromSeconds(5));
        string refusedText = null;
        _whatsApp.OnSend = async (message, token) =>
        {
            refusedText = message.Body;
            if (timesOut)
            {
                await Task.Delay(Timeout.Infinite, token);
            }

            throw new InvalidOperationException($"Refused {message.Recipient}: {message.Body}");
        };
        if (timesOut)
        {
            manager.WhatsAppTimeout = TimeSpan.FromMilliseconds(200);
        }

        var result = await manager.RequestAsync(Phone, OtpPurpose.Booking, tenantId: Clinic).WaitAsync(Deadline);

        result.Status.ShouldBe(OtpRequestStatus.Sent);
        result.Channel.ShouldBe(NotificationChannel.Sms);
        result.CanSendBySms.ShouldBeFalse();
        var code = CodeIn(_sms.Sent.Single().Body);
        code.ShouldBe(CodeIn(refusedText));
        var logs = await LogsAsync();
        logs.Select(l => (l.Channel, l.Status, l.TenantId)).ShouldBe(new[]
        {
            (NotificationChannel.WhatsApp, NotificationStatus.Failed, (int?)Clinic),
            (NotificationChannel.Sms, NotificationStatus.Sent, (int?)Clinic)
        });

        _clock.Now += TimeSpan.FromMinutes(2);
        (await SendBySmsAsync(result.Reference.Value)).Status.ShouldBe(OtpRequestStatus.NotAllowed);
        _sms.Sent.Count.ShouldBe(1);

        (await VerifyAsync(result.Reference.Value, code)).ShouldNotBeNull();
        (await VerifyAsync(result.Reference.Value, code)).ShouldBeNull();
        _logger.Lines.ShouldNotContain(line => line.Contains(code) || line.Contains("1012345678"));
    }

    [Fact]
    public async Task Parallel_Sms_Requests_Should_Send_The_Same_Code_Once()
    {
        var reference = (await RequestAsync()).Reference.Value;
        var code = CodeIn(_whatsApp.Sent.Single().Body);
        var expires = (await CodesAsync()).Single().ExpiresAt;

        _clock.Now += TimeSpan.FromSeconds(59);
        (await SendBySmsAsync(reference)).Status.ShouldBe(OtpRequestStatus.NotAllowed);
        _clock.Now += TimeSpan.FromSeconds(1);

        var results = await ParallelAsync(6, _ => SendBySmsAsync(reference));

        results.Count(r => r.Status == OtpRequestStatus.Sent).ShouldBe(1);
        results.Count(r => r.Status == OtpRequestStatus.NotAllowed).ShouldBe(5);
        CodeIn(_sms.Sent.Single().Body).ShouldBe(code);
        (await CodesAsync()).Single().ExpiresAt.ShouldBe(expires);
        (await VerifyAsync(reference, code)).ShouldNotBeNull();
        (await VerifyAsync(reference, code)).ShouldBeNull();
    }

    [Fact]
    public async Task An_Sms_Should_Need_A_Code_With_A_Minute_Left()
    {
        var first = (await RequestAsync()).Reference.Value;
        _clock.Now += TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(1);
        (await SendBySmsAsync(first)).Status.ShouldBe(OtpRequestStatus.NotAllowed);

        var second = (await RequestAsync()).Reference.Value;
        _clock.Now += TimeSpan.FromMinutes(4);
        (await SendBySmsAsync(second)).Status.ShouldBe(OtpRequestStatus.Sent);
        _sms.Sent.Count.ShouldBe(1);
    }

    [Fact]
    public async Task An_Sms_Should_Be_Refused_For_Another_Or_A_Finished_Code()
    {
        var reference = (await RequestAsync()).Reference.Value;
        var code = CodeIn(_whatsApp.Sent.Single().Body);
        _clock.Now += TimeSpan.FromMinutes(1);

        var manager = Resolve<OtpManager>();
        (await manager.SendBySmsAsync(Guid.NewGuid(), Phone, OtpPurpose.Booking)).Status
            .ShouldBe(OtpRequestStatus.NotAllowed);
        (await manager.SendBySmsAsync(reference, "01112345678", OtpPurpose.Booking)).Status
            .ShouldBe(OtpRequestStatus.NotAllowed);
        (await manager.SendBySmsAsync(reference, "not a phone", OtpPurpose.Booking)).Status
            .ShouldBe(OtpRequestStatus.NotAllowed);
        (await manager.SendBySmsAsync(reference, Phone, OtpPurpose.PasswordReset)).Status
            .ShouldBe(OtpRequestStatus.NotAllowed);

        (await VerifyAsync(reference, code)).ShouldNotBeNull();
        (await SendBySmsAsync(reference)).Status.ShouldBe(OtpRequestStatus.NotAllowed);

        var used = (await RequestAsync()).Reference.Value;
        var wrong = ((int.Parse(CodeIn(_whatsApp.Sent.Last().Body)) + 1) % 1_000_000).ToString("D6");
        for (var i = 0; i < 5; i++)
        {
            await VerifyAsync(used, wrong);
        }

        _clock.Now += TimeSpan.FromMinutes(1);
        (await SendBySmsAsync(used)).Status.ShouldBe(OtpRequestStatus.NotAllowed);
        _sms.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Code_Sent_Only_By_Sms_Should_Have_No_Backup()
    {
        _settings.WhatsAppProvider = "Disabled";
        var result = await RequestAsync();
        result.Channel.ShouldBe(NotificationChannel.Sms);
        result.CanSendBySms.ShouldBeFalse();

        _clock.Now += TimeSpan.FromMinutes(1);
        (await SendBySmsAsync(result.Reference.Value)).Status.ShouldBe(OtpRequestStatus.NotAllowed);

        _sms.Sent.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_Failed_Sms_Backup_Should_Not_Be_Paid_For_Again()
    {
        var reference = (await RequestAsync()).Reference.Value;
        _sms.OnSend = (_, _) => throw new InvalidOperationException("No");
        _clock.Now += TimeSpan.FromMinutes(1);

        (await SendBySmsAsync(reference)).Status.ShouldBe(OtpRequestStatus.SendFailed);

        _sms.OnSend = null;
        _clock.Now += TimeSpan.FromMinutes(1);
        (await SendBySmsAsync(reference)).Status.ShouldBe(OtpRequestStatus.NotAllowed);
        _sms.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_Sms_A_WhatsApp_Failure_Should_Fail_The_Send()
    {
        _settings.SmsProvider = "Disabled";
        _whatsApp.OnSend = (_, _) => throw new InvalidOperationException("No");

        var result = await RequestAsync();

        result.Status.ShouldBe(OtpRequestStatus.SendFailed);
        result.Channel.ShouldBe(NotificationChannel.WhatsApp);
        result.CanSendBySms.ShouldBeFalse();
        var code = (await CodesAsync()).Single();
        code.SmsBackupAt.ShouldBeNull();
        code.SendFailedAt.ShouldBe(_clock.Now);
    }

    [Fact]
    public async Task An_Sms_After_A_Failed_Send_Should_Start_The_Resend_Wait_Again()
    {
        _settings.SmsProvider = "Disabled";
        _whatsApp.OnSend = (_, _) => throw new InvalidOperationException("No");
        var reference = (await RequestAsync()).Reference.Value;
        _settings.SmsProvider = "Scripted";

        (await SendBySmsAsync(reference)).Status.ShouldBe(OtpRequestStatus.Sent);

        (await CodesAsync()).Single().SendFailedAt.ShouldBeNull();
        (await RequestAsync()).Status.ShouldBe(OtpRequestStatus.LimitReached);
    }

    [Fact]
    public async Task A_Backup_Should_Count_Toward_The_Resend_Wait_And_The_Day_Of_The_Phone()
    {
        var reference = (await RequestAsync()).Reference.Value;
        _clock.Now += TimeSpan.FromMinutes(1);
        (await SendBySmsAsync(reference)).Status.ShouldBe(OtpRequestStatus.Sent);
        _clock.Now += TimeSpan.FromSeconds(30);
        var early = await RequestAsync();
        early.Status.ShouldBe(OtpRequestStatus.LimitReached);
        early.ResendAfterSeconds.ShouldBe(30);

        // Ten messages in the day: eight here, and the two above.
        await AddCodesAsync(4, _clock.Now.AddHours(-2), Normalized, backup: true);
        // Past the resend wait
        _clock.Now += TimeSpan.FromMinutes(1);

        (await RequestAsync()).Status.ShouldBe(OtpRequestStatus.LimitReached);
    }

    [Fact]
    public async Task A_Backup_Should_Not_Pass_The_Daily_Limit_Of_The_Phone()
    {
        // Public codes may use seven of the ten messages. Six, so the code is the seventh and there is no room for its SMS.
        await AddCodesAsync(3, _clock.Now.AddHours(-2), Normalized, backup: true);
        var result = await RequestAsync();
        result.Status.ShouldBe(OtpRequestStatus.Sent);
        _clock.Now += TimeSpan.FromMinutes(1);

        (await SendBySmsAsync(result.Reference.Value)).Status.ShouldBe(OtpRequestStatus.NotAllowed);

        _sms.Sent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(208, true)] // Of the 210 that public codes may use
    [InlineData(209, false)]
    public async Task A_Backup_Should_Count_Toward_The_Platform_Limit(int before, bool backupFits)
    {
        await AddCodesAsync(before, _clock.Now.AddMinutes(-30));
        _whatsApp.OnSend = (_, _) => throw new InvalidOperationException("No");

        var result = await RequestAsync();

        result.Status.ShouldBe(backupFits ? OtpRequestStatus.Sent : OtpRequestStatus.SendFailed);
        _sms.Sent.Count.ShouldBe(backupFits ? 1 : 0);
        (await RequestAsync("01112345678")).Status.ShouldBe(OtpRequestStatus.LimitReached);
    }

    [Fact]
    public async Task Backups_Should_Count_Toward_The_Half_Used_Alert()
    {
        await AddCodesAsync(74, _clock.Now.AddMinutes(-1), backup: true);
        var reference = (await RequestAsync()).Reference.Value;
        _alert.HalfUsed.ShouldBeEmpty();
        _clock.Now += TimeSpan.FromMinutes(1);

        await SendBySmsAsync(reference);

        _alert.HalfUsed.ShouldBe(new[] { (150, 300) });
    }

    [Fact]
    public async Task An_Outbox_Message_Should_Go_By_WhatsApp_Once()
    {
        await HandleAsync(1);
        await HandleAsync(1);

        var message = _whatsApp.Sent.Single();
        message.Key.ShouldBe("outbox-1-whatsapp");
        message.Template.Name.ShouldBe(TestPhoneNotificationHandler.Type);
        message.Template.Language.ShouldBe("en");
        message.Template.Values.ShouldBe(new[] { new TemplateValue("Value", TestNotificationHandler.Secret) });
        _sms.Sent.ShouldBeEmpty();
        (await LogsAsync()).Single().TenantId.ShouldBe(Clinic);
    }

    [Fact]
    public async Task A_Refused_Outbox_Message_Should_Go_By_Sms_And_Not_Again_By_WhatsApp()
    {
        var attempts = 0;
        _whatsApp.OnSend = (message, _) =>
        {
            Interlocked.Increment(ref attempts);
            throw new InvalidOperationException($"Refused {message.Recipient}: {message.Body}");
        };
        _sms.OnSend = (message, _) => throw new InvalidOperationException($"Refused {message.Recipient}: {message.Body}");
        await EnqueueAsync(1);

        await ProcessAsync();

        var failed = (await MessagesAsync()).Single();
        failed.ProcessedAt.ShouldBeNull();
        failed.LastError.ShouldContain("could not send the Sms message");
        ShouldHaveNothingSensitive(_logger.Lines.Append(failed.LastError));

        _sms.OnSend = null;
        _clock.Now += TimeSpan.FromHours(1);
        await ProcessAsync();
        await HandleAsync(failed.Id);

        attempts.ShouldBe(1);
        _sms.Sent.Count.ShouldBe(1);
        (await MessagesAsync()).Single().ProcessedAt.ShouldNotBeNull();
        (await LogsAsync()).Select(l => (l.Channel, l.Status)).ShouldBe(new[]
        {
            (NotificationChannel.WhatsApp, NotificationStatus.Failed),
            (NotificationChannel.Sms, NotificationStatus.Sent)
        });
        ShouldHaveNothingSensitive(_logger.Lines);
        (await StringColumnsContainingAsync(TestNotificationHandler.Secret)).ShouldBeEmpty();
        (await StringColumnsContainingAsync("1012345678")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_Sms_A_Refused_Outbox_Message_Should_Be_Retried_By_WhatsApp()
    {
        _settings.SmsProvider = "Disabled";
        var attempts = 0;
        _whatsApp.OnSend = (_, _) => Interlocked.Increment(ref attempts) == 1
            ? throw new InvalidOperationException("No")
            : Task.CompletedTask;
        await EnqueueAsync(1);

        await ProcessAsync();
        _clock.Now += TimeSpan.FromHours(1);
        await ProcessAsync();

        attempts.ShouldBe(2);
        (await MessagesAsync()).Single().ProcessedAt.ShouldNotBeNull();
        (await LogsAsync()).Single().Channel.ShouldBe(NotificationChannel.WhatsApp);
    }

    [Fact]
    public async Task Two_Processors_Should_Send_One_Sms_For_Each_Refused_Message()
    {
        var attempts = 0;
        _whatsApp.OnSend = (_, _) =>
        {
            Interlocked.Increment(ref attempts);
            throw new InvalidOperationException("No");
        };
        await EnqueueAsync(30);

        async Task DrainAsync()
        {
            while (await ProcessAsync() > 0)
            {
            }
        }

        await Task.WhenAll(Task.Run(DrainAsync), Task.Run(DrainAsync)).WaitAsync(Deadline);

        attempts.ShouldBe(30);
        _sms.Sent.Count.ShouldBe(30);
        (await LogsAsync()).Count.ShouldBe(60);
        (await MessagesAsync()).ShouldAllBe(m => m.ProcessedAt != null);
    }

    [Theory]
    [InlineData(NotificationChannel.WhatsApp)]
    [InlineData(NotificationChannel.Sms)]
    public async Task A_Message_Being_Sent_Should_Not_Be_Sent_By_Another_Attempt(NotificationChannel busy)
    {
        var sending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<NotificationMessage, CancellationToken, Task> block = async (_, _) =>
        {
            sending.TrySetResult();
            await finish.Task.WaitAsync(Deadline);
        };
        if (busy == NotificationChannel.WhatsApp)
        {
            _whatsApp.OnSend = block;
        }
        else
        {
            _whatsApp.OnSend = (_, _) => throw new InvalidOperationException("No");
            _sms.OnSend = block;
        }

        var first = Task.Run(() => HandleAsync(1));
        await sending.Task.WaitAsync(Deadline);
        var whatsAppAttempt = Resolve<NotificationManager>().SendAsync(
            NotificationChannel.WhatsApp, Phone, null, "Text", 1);

        await Should.ThrowAsync<NotificationBusyException>(() => HandleAsync(1).WaitAsync(Deadline));
        await Should.ThrowAsync<NotificationBusyException>(() => whatsAppAttempt.WaitAsync(Deadline));

        finish.SetResult();
        await first;
        (_sms.Sent.Count + _whatsApp.Sent.Count).ShouldBe(1);
    }

    private Task<OtpRequestResult> RequestAsync(string phone = Phone)
    {
        return Resolve<OtpManager>().RequestAsync(phone, OtpPurpose.Booking, tenantId: Clinic);
    }

    private Task<OtpRequestResult> SendBySmsAsync(Guid reference)
    {
        return Resolve<OtpManager>().SendBySmsAsync(reference, Phone, OtpPurpose.Booking, Clinic);
    }

    private Task<string> VerifyAsync(Guid reference, string code)
    {
        return Resolve<OtpManager>().VerifyAsync(reference, Phone, OtpPurpose.Booking, code);
    }

    private static string CodeIn(string text)
    {
        return Regex.Match(text, "[0-9]{6}").Value;
    }

    private static void ShouldHaveNothingSensitive(IEnumerable<string> texts)
    {
        foreach (var text in texts)
        {
            text.ShouldNotContain("1012345678");
            text.ShouldNotContain("1234 5678");
            text.ShouldNotContain(TestNotificationHandler.Secret);
        }
    }

    private Task HandleAsync(long messageId)
    {
        return Resolve<TestPhoneNotificationHandler>().HandleAsync(messageId, "{}", CancellationToken.None);
    }

    private async Task<int> ProcessAsync()
    {
        return await Resolve<OutboxProcessor>().ProcessBatchAsync();
    }

    private Task EnqueueAsync(int count)
    {
        return InUnitOfWorkAsync(async () =>
        {
            for (var i = 0; i < count; i++)
            {
                await Resolve<IOutbox>().EnqueueAsync(TestPhoneNotificationHandler.Type, new { Id = i });
            }
        });
    }

    private Task AddCodesAsync(int count, DateTime created, string phone = null, bool backup = false)
    {
        return InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            context.OtpCodes.AddRange(Enumerable.Range(0, count).Select(_ => new OtpCode
            {
                PublicId = Guid.NewGuid(),
                Phone = phone ?? "+2015" + Guid.NewGuid().ToString("N").Substring(0, 8),
                Purpose = OtpPurpose.Booking,
                CodeHash = new byte[OtpCode.HashLength],
                CreationTime = created,
                ExpiresAt = created.AddMinutes(5),
                SmsBackupAt = backup ? created : null
            }));
            await context.SaveChangesAsync();
        });
    }

    private Task<NabdaDbContext> ContextAsync()
    {
        return Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
    }

    private Task<List<OtpCode>> CodesAsync()
    {
        return InUnitOfWorkAsync(async () => await (await ContextAsync()).OtpCodes.AsNoTracking().ToListAsync());
    }

    private Task<List<NotificationLog>> LogsAsync()
    {
        return InUnitOfWorkAsync(async () =>
            await (await ContextAsync()).NotificationLogs.AsNoTracking().OrderBy(l => l.Id).ToListAsync());
    }

    private Task<List<OutboxMessage>> MessagesAsync()
    {
        return InUnitOfWorkAsync(async () => await (await ContextAsync()).OutboxMessages.AsNoTracking().ToListAsync());
    }
}
