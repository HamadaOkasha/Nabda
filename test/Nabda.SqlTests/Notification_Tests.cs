using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Abp.Timing;
using Castle.Core.Logging;
using Microsoft.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using Nabda.Notifications;
using Nabda.Outbox;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class Notification_Tests : NabdaSqlTestBase, IAsyncLifetime
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    private readonly SmsScript _script;
    private readonly RecordingLogger _logger;
    private readonly ManualClockProvider _clock = new();
    private IClockProvider _previousClock;

    public Notification_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        _script = Resolve<SmsScript>();
        _logger = (RecordingLogger)Resolve<ILogger>();
    }

    public async Task InitializeAsync()
    {
        _previousClock = Clock.Provider;
        Clock.Provider = _clock;
        _script.Reset();
        _logger.Lines.Clear();

        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            await context.OutboxMessages.ExecuteDeleteAsync();
            await context.NotificationLogs.ExecuteDeleteAsync();
            await context.NotificationTemplates.ExecuteDeleteAsync();
            context.NotificationTemplates.Add(new NotificationTemplate
            {
                EventType = TestNotificationHandler.Type,
                Channel = NotificationChannel.Sms,
                Language = "en",
                Body = "Your value is {Value}"
            });
            await context.SaveChangesAsync();
        });
    }

    public Task DisposeAsync()
    {
        Clock.Provider = _previousClock;
        _script.Reset();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Should_Send_The_Template_Once_However_Often_The_Message_Is_Handled()
    {
        await HandleAsync(1);
        await HandleAsync(1);
        _clock.Now += TimeSpan.FromDays(1);
        await HandleAsync(1);

        var sent = _script.Sent.Single();
        sent.Recipient.ShouldBe("+201012345678");
        sent.Body.ShouldBe($"Your value is {TestNotificationHandler.Secret}");

        var log = (await LogsAsync()).Single();
        log.OutboxMessageId.ShouldBe(1);
        log.Provider.ShouldBe("Scripted");
        log.MaskedPhone.ShouldBe("+201******678");
        log.Status.ShouldBe(NotificationStatus.Sent);
        log.ProviderMessageId.ShouldBe("provider-id");
        log.Cost.ShouldBe(0.25m);
        _logger.Lines.ShouldContain(line => line.Contains("+201******678") && line.Contains("cost 0.25"));
        ShouldHaveNothingSensitive(_logger.Lines);
    }

    [Fact]
    public async Task A_Second_Attempt_Should_Not_Send_While_The_First_Is_Sending()
    {
        var sending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _script.OnSend = async _ =>
        {
            // The row is committed before the provider is called, and no transaction is open here.
            sending.TrySetResult();
            await finish.Task.WaitAsync(Deadline);
        };

        var first = Task.Run(() => HandleAsync(1));
        await sending.Task.WaitAsync(Deadline);
        (await LogsAsync()).Single().Status.ShouldBe(NotificationStatus.Sending);

        // It must fail, not succeed: the outbox would otherwise mark the message as done.
        await Should.ThrowAsync<NotificationException>(() => HandleAsync(1).WaitAsync(Deadline));

        finish.SetResult();
        await first;
        _script.Sent.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Attempts_That_Start_Together_Should_Send_Once()
    {
        for (var messageId = 1; messageId <= 20; messageId++)
        {
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var attempts = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
            {
                await start.Task;
                try
                {
                    await HandleAsync(messageId);
                }
                catch (Exception)
                {
                    // Losing the race is a failed attempt, which the outbox retries.
                }
            })).ToArray();
            start.SetResult();
            await Task.WhenAll(attempts).WaitAsync(Deadline);

            _script.Sent.Count.ShouldBe(messageId);
        }

        (await LogsAsync()).ShouldAllBe(l => l.Status == NotificationStatus.Sent);
    }

    [Fact]
    public async Task Two_Processors_Should_Send_Each_Message_Once()
    {
        await EnqueueAsync(50);

        async Task DrainAsync()
        {
            while (await ProcessAsync() > 0)
            {
            }
        }

        await Task.WhenAll(Task.Run(DrainAsync), Task.Run(DrainAsync)).WaitAsync(Deadline);

        _script.Sent.Count.ShouldBe(50);
        (await LogsAsync()).Select(l => l.OutboxMessageId).Distinct().Count().ShouldBe(50);
        (await MessagesAsync()).ShouldAllBe(m => m.ProcessedAt != null);
    }

    [Fact]
    public async Task An_Attempt_That_Was_Never_Recorded_Should_Be_Sent_Again()
    {
        // As left by a process that stopped between saving the row and saving the result
        await InUnitOfWorkAsync(async () => (await ContextAsync()).NotificationLogs.Add(new NotificationLog
        {
            OutboxMessageId = 1,
            Channel = NotificationChannel.Sms,
            Provider = "Scripted",
            MaskedPhone = "+201******678",
            Status = NotificationStatus.Sending,
            AttemptedAt = _clock.Now,
            CreationTime = _clock.Now
        }));

        _clock.Now += NotificationManager.AbandonedAfter - TimeSpan.FromSeconds(1);
        await Should.ThrowAsync<NotificationException>(() => HandleAsync(1));
        _script.Sent.ShouldBeEmpty();

        _clock.Now += TimeSpan.FromSeconds(1);
        await HandleAsync(1);

        _script.Sent.Count.ShouldBe(1);
        (await LogsAsync()).Single().Status.ShouldBe(NotificationStatus.Sent);
    }

    [Fact]
    public async Task A_Provider_Failure_Should_Be_Retried_And_Leave_Nothing_Sensitive()
    {
        _script.OnSend = message => throw new InvalidOperationException(
            $"Refused {message.Recipient} mona@example.com: {message.Body}",
            new TimeoutException(message.Body));
        await EnqueueAsync(1);

        await ProcessAsync();

        var failed = (await MessagesAsync()).Single();
        failed.ProcessedAt.ShouldBeNull();
        failed.LastError.ShouldContain("Scripted could not send the Sms message: InvalidOperationException, TimeoutException.");
        (await LogsAsync()).Single().Status.ShouldBe(NotificationStatus.Failed);
        ShouldHaveNothingSensitive(_logger.Lines.Append(failed.LastError));
        _logger.Lines.ShouldContain(line => line.Contains("+201******678"));

        _script.OnSend = null;
        _clock.Now += TimeSpan.FromHours(1);
        await ProcessAsync();

        _script.Sent.Count.ShouldBe(1);
        (await MessagesAsync()).Single().ProcessedAt.ShouldNotBeNull();
        (await LogsAsync()).Single().Status.ShouldBe(NotificationStatus.Sent);
    }

    [Fact]
    public async Task A_Template_Error_Should_Send_Nothing()
    {
        await InUnitOfWorkAsync(async () => await (await ContextAsync()).NotificationTemplates
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Body, "Your value is {Other}")));

        (await Should.ThrowAsync<FormatException>(() => HandleAsync(1))).Message.ShouldContain("Other");

        await InUnitOfWorkAsync(async () => await (await ContextAsync()).NotificationTemplates
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsActive, false)));

        await Should.ThrowAsync<NotificationException>(() => HandleAsync(1));
        _script.Sent.ShouldBeEmpty();
        (await LogsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Text_Sent_Without_The_Outbox_Should_Be_Logged_Each_Time()
    {
        var notifications = Resolve<NotificationManager>();

        await notifications.SendAsync(NotificationChannel.Sms, "01012345678", null, "Code 1");
        await notifications.SendAsync(NotificationChannel.Sms, "01012345678", null, "Code 2");

        _script.Sent.Count.ShouldBe(2);
        (await LogsAsync()).Count(l => l.OutboxMessageId == null && l.Status == NotificationStatus.Sent).ShouldBe(2);
    }

    [Fact]
    public async Task Should_Not_Send_Inside_A_Transaction_Or_To_Other_Numbers()
    {
        var notifications = Resolve<NotificationManager>();

        await InUnitOfWorkAsync(() => Should.ThrowAsync<InvalidOperationException>(
            () => notifications.SendAsync(NotificationChannel.Sms, "01012345678", null, "Text")));
        var exception = await Should.ThrowAsync<NotificationException>(
            () => notifications.SendAsync(NotificationChannel.Sms, "+966501234567", null, "Text"));

        exception.Message.ShouldNotContain("966501234567");
        _script.Sent.ShouldBeEmpty();
    }

    private static void ShouldHaveNothingSensitive(IEnumerable<string> texts)
    {
        foreach (var text in texts)
        {
            text.ShouldNotContain("1012345678");
            text.ShouldNotContain("1234 5678");
            text.ShouldNotContain("mona@example.com");
            text.ShouldNotContain(TestNotificationHandler.Secret);
        }
    }

    private async Task HandleAsync(long messageId)
    {
        var handler = Resolve<TestNotificationHandler>();
        await handler.HandleAsync(messageId, "{}", CancellationToken.None);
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
                await Resolve<IOutbox>().EnqueueAsync(TestNotificationHandler.Type, new { Id = i });
            }
        });
    }

    private Task<NabdaDbContext> ContextAsync()
    {
        return Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
    }

    private Task<List<NotificationLog>> LogsAsync()
    {
        return InUnitOfWorkAsync(async () => await (await ContextAsync()).NotificationLogs.AsNoTracking().ToListAsync());
    }

    private Task<List<OutboxMessage>> MessagesAsync()
    {
        return InUnitOfWorkAsync(async () => await (await ContextAsync()).OutboxMessages.AsNoTracking().ToListAsync());
    }
}
