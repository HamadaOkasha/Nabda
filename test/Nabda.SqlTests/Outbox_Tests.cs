using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using Nabda.MultiTenancy;
using Nabda.Outbox;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using Xunit;

namespace Nabda.SqlTests;

public class Outbox_Tests : NabdaSqlTestBase, IAsyncLifetime
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    private readonly OutboxScript _script;
    private readonly RecordingOutboxAlert _alert;
    private readonly ManualClockProvider _clock = new();
    private IClockProvider _previousClock;

    public Outbox_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        _script = Resolve<OutboxScript>();
        _alert = (RecordingOutboxAlert)Resolve<IOutboxAlert>();
    }

    public async Task InitializeAsync()
    {
        _previousClock = Clock.Provider;
        Clock.Provider = _clock;
        _script.Reset();
        _alert.Alerts.Clear();

        await InUnitOfWorkAsync(async () => await (await ContextAsync()).OutboxMessages.ExecuteDeleteAsync());
    }

    public Task DisposeAsync()
    {
        Clock.Provider = _previousClock;
        _script.Reset();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task A_Rolled_Back_Transaction_Should_Leave_No_Message()
    {
        using (Resolve<IUnitOfWorkManager>().Begin(TransactionScopeOption.RequiresNew))
        {
            await Resolve<IOutbox>().EnqueueAsync(TestOutboxHandler.Type, new { Id = 1 });
            await Resolve<IUnitOfWorkManager>().Current.SaveChangesAsync();
            (await (await ContextAsync()).OutboxMessages.CountAsync()).ShouldBe(1);

            // Disposed without completing
        }

        (await ProcessAsync()).ShouldBe(0);
        (await MessagesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Enqueue_Should_Take_The_Tenant_From_The_Unit_Of_Work()
    {
        var tenantId = await CreateTenantAsync();

        await EnqueueAsync(tenantId, payload: new { AppointmentId = 5, TenantId = 99 });

        var message = (await MessagesAsync()).Single();
        message.TenantId.ShouldBe(tenantId);
        message.PayloadJson.ShouldBe("{\"AppointmentId\":5,\"TenantId\":99}");
        message.NextAttemptAt.ShouldBe(_clock.Now);
    }

    [Fact]
    public async Task Enqueue_Should_Need_A_Transaction()
    {
        var outbox = Resolve<IOutbox>();

        await Should.ThrowAsync<InvalidOperationException>(
            () => outbox.EnqueueAsync(TestOutboxHandler.Type, new { Id = 1 }));

        using (var unitOfWork = Resolve<IUnitOfWorkManager>().Begin(
            new UnitOfWorkOptions { IsTransactional = false }))
        {
            await Should.ThrowAsync<InvalidOperationException>(
                () => outbox.EnqueueAsync(TestOutboxHandler.Type, new { Id = 1 }));
            await unitOfWork.CompleteAsync();
        }

        (await MessagesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_Handler_Should_Run_With_The_Tenant_Of_The_Message_And_No_Transaction()
    {
        var tenantId = await CreateTenantAsync();
        await EnqueueAsync(tenantId);
        await EnqueueAsync(null);

        await ProcessAsync();

        var ids = (await MessagesAsync()).Select(m => m.Id).ToArray();
        _script.Handled.OrderBy(h => h.Id).ShouldBe(new[]
        {
            new HandledMessage(ids[0], tenantId, tenantId, false),
            new HandledMessage(ids[1], null, null, false)
        });
        (await MessagesAsync()).ShouldAllBe(m => m.ProcessedAt == _clock.Now && m.LockedUntil == null && m.Attempts == 1);
    }

    [Fact]
    public async Task Two_Processors_Should_Handle_Each_Message_Once()
    {
        await EnqueueAsync(null, count: 200);

        // Neither processor can go on until both are running a handler.
        var running = 0;
        var bothRunning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _script.OnHandle = async (_, _) =>
        {
            if (Interlocked.Increment(ref running) == 2)
            {
                bothRunning.SetResult();
            }

            await bothRunning.Task.WaitAsync(Deadline);
        };

        async Task<int> DrainAsync()
        {
            var total = 0;
            int claimed;
            while ((claimed = await ProcessAsync()) > 0)
            {
                total += claimed;
            }

            return total;
        }

        var totals = await Task.WhenAll(Task.Run(DrainAsync), Task.Run(DrainAsync)).WaitAsync(Deadline);

        bothRunning.Task.IsCompletedSuccessfully.ShouldBeTrue();
        totals.ShouldAllBe(total => total > 0);
        totals.Sum().ShouldBe(200);
        _script.Handled.Count.ShouldBe(200);
        _script.Handled.Select(h => h.Id).Distinct().Count().ShouldBe(200);
        (await MessagesAsync()).ShouldAllBe(m => m.ProcessedAt != null);
    }

    [Fact]
    public async Task A_Claim_Should_Skip_Rows_That_Another_Transaction_Is_Claiming()
    {
        await EnqueueAsync(null, count: 3);
        var messages = Resolve<IOutboxMessageRepository>();

        Task<List<OutboxMessage>> ClaimAsync(int count) =>
            messages.ClaimBatchAsync(Guid.NewGuid(), _clock.Now, _clock.Now.AddMinutes(5), count);

        await InUnitOfWorkAsync(async () =>
        {
            var first = await ClaimAsync(2);

            // The first claim is not committed yet, so only READPAST lets this one finish.
            var second = await InUnitOfWorkAsync(() => ClaimAsync(10)).WaitAsync(Deadline);

            first.Count.ShouldBe(2);
            second.Count.ShouldBe(1);
            first.Select(m => m.Id).ShouldNotContain(second[0].Id);
        });
    }

    [Fact]
    public async Task Only_An_Expired_Claim_Should_Be_Taken_Again()
    {
        await EnqueueAsync(null);
        var messages = Resolve<IOutboxMessageRepository>();

        // A worker that claimed the message and then crashed
        await InUnitOfWorkAsync(() => messages.ClaimBatchAsync(
            Guid.NewGuid(), _clock.Now, _clock.Now + OutboxProcessor.LeaseDuration, 1));

        _clock.Now += OutboxProcessor.LeaseDuration - TimeSpan.FromSeconds(1);
        (await ProcessAsync()).ShouldBe(0);

        _clock.Now += TimeSpan.FromSeconds(1);
        (await ProcessAsync()).ShouldBe(1);
        (await MessagesAsync()).Single().ProcessedAt.ShouldBe(_clock.Now);
    }

    [Fact]
    public async Task A_Lost_Claim_Should_Not_Overwrite_The_Result_Or_Run_The_Rest()
    {
        await EnqueueAsync(null, count: 2);
        var ids = (await MessagesAsync()).Select(m => m.Id).ToArray();
        var first = true;

        _script.OnHandle = async (_, _) =>
        {
            if (!first)
            {
                return;
            }

            // The lease runs out and another processor does both messages, then the slow handler fails.
            first = false;
            _clock.Now += OutboxProcessor.LeaseDuration;
            (await ProcessAsync()).ShouldBe(2);
            throw new TimeoutException("Too late");
        };

        await ProcessAsync();

        _script.Handled.Select(h => h.Id).ShouldBe(new[] { ids[0], ids[0], ids[1] });
        (await MessagesAsync()).ShouldAllBe(m => m.ProcessedAt != null && m.LastError == null && m.Attempts <= 2);
    }

    [Fact]
    public async Task Failures_Should_Wait_Longer_Each_Time_Then_Alert_Once()
    {
        await EnqueueAsync(null);
        _script.OnHandle = (_, _) => throw new TimeoutException("No answer");

        foreach (var seconds in new[] { 60, 120, 240, 480, 960, 1920, 3600 })
        {
            (await ProcessAsync()).ShouldBe(1);
            (await MessagesAsync()).Single().NextAttemptAt.ShouldBe(_clock.Now.AddSeconds(seconds));

            _clock.Now = _clock.Now.AddSeconds(seconds - 1);
            (await ProcessAsync()).ShouldBe(0);
            _clock.Now = _clock.Now.AddSeconds(1);
        }

        _alert.Alerts.ShouldBeEmpty();
        (await ProcessAsync()).ShouldBe(1);

        var message = (await MessagesAsync()).Single();
        message.Attempts.ShouldBe(8);
        message.FailedAt.ShouldBe(_clock.Now);
        message.ProcessedAt.ShouldBeNull();
        message.LastError.ShouldBe("TimeoutException: No answer");

        _clock.Now = _clock.Now.AddDays(1);
        (await ProcessAsync()).ShouldBe(0);
        _script.Handled.Count.ShouldBe(8);
        _alert.Alerts.ShouldBe(new[] { (message.Id, TestOutboxHandler.Type) });
    }

    [Fact]
    public async Task A_Message_Whose_Attempts_Were_Never_Recorded_Should_Be_Given_Up()
    {
        await EnqueueAsync(null);
        await InUnitOfWorkAsync(async () => await (await ContextAsync()).OutboxMessages
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Attempts, 8)));

        await ProcessAsync();

        _script.Handled.ShouldBeEmpty();
        _alert.Alerts.Count.ShouldBe(1);
        (await MessagesAsync()).Single().FailedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_Failing_Message_Should_Not_Stop_The_Others()
    {
        await EnqueueAsync(null, payload: new { Id = 123456 });
        await EnqueueAsync(null, eventType: "Unknown");
        await EnqueueAsync(null);

        var failingId = (await MessagesAsync())[0].Id;
        _script.OnHandle = (id, _) => id == failingId
            ? throw new FormatException("Bad {\"Id\":123456} " + new string('x', 1000))
            : Task.CompletedTask;

        await ProcessAsync();

        var messages = await MessagesAsync();
        messages[0].ProcessedAt.ShouldBeNull();
        messages[0].LastError.ShouldStartWith("FormatException: Bad [payload] ");
        messages[0].LastError.Length.ShouldBe(OutboxMessage.MaxLastErrorLength);
        messages[0].NextAttemptAt.ShouldBe(_clock.Now.AddSeconds(60));
        messages[1].ProcessedAt.ShouldBeNull();
        messages[1].LastError.ShouldContain("No handler for event type 'Unknown'");
        messages[2].ProcessedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Stopping_Should_Release_Messages_Without_Counting_Them()
    {
        await EnqueueAsync(null, count: 3);
        using var stopping = new CancellationTokenSource();

        // The first handler finishes while the worker is stopping, so the other two are not started.
        _script.OnHandle = (_, _) =>
        {
            stopping.Cancel();
            return Task.CompletedTask;
        };

        await Resolve<OutboxProcessor>().ProcessBatchAsync(stopping.Token);

        var messages = await MessagesAsync();
        messages[0].ProcessedAt.ShouldNotBeNull();
        messages.Skip(1).ShouldAllBe(m => m.ProcessedAt == null && m.Attempts == 0 && m.LockedUntil == null);
    }

    [Fact]
    public async Task A_Handler_With_Any_Class_Name_Should_Be_Found()
    {
        await EnqueueAsync(null, eventType: ReminderSender.Type);

        await ProcessAsync();

        (await MessagesAsync()).Single().ProcessedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Stopping_During_A_Handler_Should_Not_Count_The_Attempt()
    {
        await EnqueueAsync(null);
        await InUnitOfWorkAsync(async () => await (await ContextAsync()).OutboxMessages
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Attempts, 7)));
        using var stopping = new CancellationTokenSource();
        _script.OnHandle = (_, token) =>
        {
            stopping.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        };

        await Resolve<OutboxProcessor>().ProcessBatchAsync(stopping.Token);

        var message = (await MessagesAsync()).Single();
        message.Attempts.ShouldBe(7);
        message.LockedUntil.ShouldBeNull();
        message.FailedAt.ShouldBeNull();
        _alert.Alerts.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Handler_That_Hangs_Should_Be_Cancelled_And_Retried()
    {
        await EnqueueAsync(null);
        _script.OnHandle = (_, token) => Task.Delay(Deadline, token);
        var processor = Resolve<OutboxProcessor>();
        processor.HandlerTimeout = TimeSpan.FromMilliseconds(50);

        await processor.ProcessBatchAsync();

        var message = (await MessagesAsync()).Single();
        message.ProcessedAt.ShouldBeNull();
        message.LastError.ShouldStartWith("TaskCanceledException");
        message.NextAttemptAt.ShouldBe(_clock.Now.AddSeconds(60));
    }

    private Task<int> CreateTenantAsync()
    {
        return InUnitOfWorkAsync(async () =>
        {
            var name = "Outbox" + Guid.NewGuid().ToString("N");
            var tenant = (await ContextAsync()).Tenants.Add(new Tenant(name, name)).Entity;
            await Resolve<IUnitOfWorkManager>().Current.SaveChangesAsync();
            return tenant.Id;
        });
    }

    private Task<int> ProcessAsync()
    {
        return Resolve<OutboxProcessor>().ProcessBatchAsync();
    }

    private Task EnqueueAsync(int? tenantId, int count = 1, string eventType = TestOutboxHandler.Type, object payload = null)
    {
        return InUnitOfWorkAsync(async () =>
        {
            using (Resolve<IUnitOfWorkManager>().Current.SetTenantId(tenantId))
            {
                for (var i = 0; i < count; i++)
                {
                    await Resolve<IOutbox>().EnqueueAsync(eventType, payload ?? new { Id = i });
                }

                await Resolve<IUnitOfWorkManager>().Current.SaveChangesAsync();
            }
        });
    }

    private Task<List<OutboxMessage>> MessagesAsync()
    {
        return InUnitOfWorkAsync(async () =>
            await (await ContextAsync()).OutboxMessages.AsNoTracking().OrderBy(m => m.Id).ToListAsync());
    }

    private Task<NabdaDbContext> ContextAsync()
    {
        return Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
    }
}
