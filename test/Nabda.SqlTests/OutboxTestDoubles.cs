using Abp.Dependency;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Abp.Runtime.Session;
using Abp.Timing;
using Nabda.EntityFrameworkCore;
using Nabda.Outbox;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.SqlTests;

public record HandledMessage(long Id, int? SessionTenantId, int? UnitOfWorkTenantId, bool InTransaction);

/// <summary>What the test handler does, and what it has seen.</summary>
public class OutboxScript : ISingletonDependency
{
    public ConcurrentQueue<HandledMessage> Handled { get; } = new();

    public Func<long, CancellationToken, Task> OnHandle { get; set; }

    public void Reset()
    {
        Handled.Clear();
        OnHandle = null;
    }
}

public class TestOutboxHandler : IOutboxHandler
{
    public const string Type = "Test";

    private readonly OutboxScript _script;
    private readonly IAbpSession _session;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IDbContextProvider<NabdaDbContext> _dbContextProvider;

    public TestOutboxHandler(
        OutboxScript script,
        IAbpSession session,
        IUnitOfWorkManager unitOfWorkManager,
        IDbContextProvider<NabdaDbContext> dbContextProvider)
    {
        _script = script;
        _session = session;
        _unitOfWorkManager = unitOfWorkManager;
        _dbContextProvider = dbContextProvider;
    }

    public string EventType => Type;

    public async Task HandleAsync(long messageId, string payloadJson, CancellationToken cancellationToken)
    {
        var context = await _dbContextProvider.GetDbContextAsync();

        _script.Handled.Enqueue(new HandledMessage(
            messageId,
            _session.TenantId,
            _unitOfWorkManager.Current.GetTenantId(),
            context.Database.CurrentTransaction != null));

        if (_script.OnHandle != null)
        {
            await _script.OnHandle(messageId, cancellationToken);
        }
    }
}

/// <summary>A handler whose name and lifestyle differ from the usual ones.</summary>
public class ReminderSender : IOutboxHandler, ISingletonDependency
{
    public const string Type = "Reminder";

    public string EventType => Type;

    public Task HandleAsync(long messageId, string payloadJson, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

public class RecordingOutboxAlert : IOutboxAlert
{
    public ConcurrentQueue<(long Id, string EventType)> Alerts { get; } = new();

    public Task MessageFailedAsync(long messageId, string eventType)
    {
        Alerts.Enqueue((messageId, eventType));
        return Task.CompletedTask;
    }
}

/// <summary>A clock that moves only when a test moves it.</summary>
public class ManualClockProvider : IClockProvider
{
    public DateTime Now { get; set; } = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public DateTimeKind Kind => DateTimeKind.Utc;

    public bool SupportsMultipleTimezone => false;

    public DateTime Normalize(DateTime dateTime) => ClockProviders.Utc.Normalize(dateTime);
}
