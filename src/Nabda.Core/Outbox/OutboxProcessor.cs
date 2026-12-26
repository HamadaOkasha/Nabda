using Abp.Configuration;
using Abp.Dependency;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.Timing;
using Castle.Core.Logging;
using Nabda.Configuration;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Outbox;

/// <summary>
/// Runs the handlers of due outbox messages. Any number of processors can work at the same time.
/// </summary>
/// <remarks>
/// Delivery is at least once: if the process stops after a handler has sent something but before the result
/// is saved, or a handler runs longer than <see cref="LeaseDuration"/>, the message is handled again.
/// Handlers get the message ID to detect that.
/// </remarks>
public class OutboxProcessor : ITransientDependency
{
    public const int BatchSize = 20;
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);

    /// <summary>Shorter than the lease, so that a slow handler stops before the message is taken again.</summary>
    public TimeSpan HandlerTimeout { get; set; } = LeaseDuration - TimeSpan.FromMinutes(1);

    public ILogger Logger { get; set; } = NullLogger.Instance;

    private readonly IOutboxMessageRepository _messages;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IAbpSession _session;
    private readonly ISettingManager _settingManager;
    private readonly IIocManager _iocManager;
    private readonly IOutboxAlert _alert;

    public OutboxProcessor(
        IOutboxMessageRepository messages,
        IUnitOfWorkManager unitOfWorkManager,
        IAbpSession session,
        ISettingManager settingManager,
        IIocManager iocManager,
        IOutboxAlert alert)
    {
        _messages = messages;
        _unitOfWorkManager = unitOfWorkManager;
        _session = session;
        _settingManager = settingManager;
        _iocManager = iocManager;
        _alert = alert;
    }

    /// <returns>The number of messages claimed.</returns>
    public async Task<int> ProcessBatchAsync(CancellationToken cancellationToken = default)
    {
        var claimId = Guid.NewGuid();

        var batch = await InTransactionAsync(() =>
        {
            var now = Clock.Now;
            return _messages.ClaimBatchAsync(claimId, now, now + LeaseDuration, BatchSize);
        });

        foreach (var message in batch.OrderBy(m => m.NextAttemptAt).ThenBy(m => m.Id))
        {
            try
            {
                await ProcessAsync(message, claimId, cancellationToken);
            }
            catch (Exception exception)
            {
                // Saving the result failed. The message is taken again when the lease expires.
                Logger.Error($"Outbox message {message.Id} ({message.EventType}) could not be saved.", exception);
            }
        }

        return batch.Count;
    }

    private async Task ProcessAsync(OutboxMessage message, Guid claimId, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            await ReleaseAsync(message, claimId);
            return;
        }

        var maxAttempts = await GetSettingAsync(AppSettingNames.OutboxMaxAttempts);

        // Every attempt was started but none was recorded: the handler probably takes the process down.
        if (message.Attempts >= maxAttempts)
        {
            await GiveUpAsync(message, claimId);
            return;
        }

        // Earlier messages of the batch may have used up the lease, so renew it and check the claim.
        message.Attempts++;
        message.LockedUntil = Clock.Now + LeaseDuration;
        if (!await SaveAsync(message, claimId))
        {
            return;
        }

        try
        {
            await HandleAsync(message, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping is not a failed attempt.
            message.Attempts--;
            await ReleaseAsync(message, claimId);
            return;
        }
        catch (Exception exception)
        {
            message.LastError = Describe(exception, message.PayloadJson);
            Logger.Warn($"Outbox message {message.Id} ({message.EventType}) failed: {message.LastError}");

            if (message.Attempts >= maxAttempts)
            {
                await GiveUpAsync(message, claimId);
            }
            else
            {
                message.NextAttemptAt = Clock.Now + await GetRetryDelayAsync(message.Attempts);
                await ReleaseAsync(message, claimId);
            }

            return;
        }

        message.ProcessedAt = Clock.Now;
        message.LastError = null;
        await ReleaseAsync(message, claimId);
    }

    private async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        // By class, because ABP registers a handler under the interface only if their names match.
        var handlers = _iocManager.IocContainer.Kernel.GetAssignableHandlers(typeof(IOutboxHandler))
            .Select(component => (IOutboxHandler)_iocManager.Resolve(component.ComponentModel.Implementation))
            .ToList();
        try
        {
            var handler = handlers.SingleOrDefault(h => h.EventType == message.EventType)
                ?? throw new InvalidOperationException($"No handler for event type '{message.EventType}'.");

            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            using (_session.Use(message.TenantId, null))
            using (var unitOfWork = _unitOfWorkManager.Begin(new UnitOfWorkOptions
            {
                Scope = TransactionScopeOption.RequiresNew,
                IsTransactional = false
            }))
            {
                timeout.CancelAfter(HandlerTimeout);
                await handler.HandleAsync(message.Id, message.PayloadJson, timeout.Token);
                await unitOfWork.CompleteAsync();
            }
        }
        finally
        {
            handlers.ForEach(_iocManager.Release);
        }
    }

    private async Task GiveUpAsync(OutboxMessage message, Guid claimId)
    {
        message.FailedAt = Clock.Now;

        // Only the claim that marks the message as failed raises the alert.
        if (await ReleaseAsync(message, claimId))
        {
            await _alert.MessageFailedAsync(message.Id, message.EventType);
        }
    }

    private Task<bool> ReleaseAsync(OutboxMessage message, Guid claimId)
    {
        message.LockedUntil = null;
        message.ClaimId = null;
        return SaveAsync(message, claimId);
    }

    private Task<bool> SaveAsync(OutboxMessage message, Guid claimId)
    {
        return InTransactionAsync(() => _messages.SaveIfClaimedAsync(message, claimId));
    }

    private async Task<T> InTransactionAsync<T>(Func<Task<T>> work)
    {
        // ABP defaults to ReadUncommitted, which does not allow the READPAST hint of the claim.
        using var unitOfWork = _unitOfWorkManager.Begin(new UnitOfWorkOptions
        {
            Scope = TransactionScopeOption.RequiresNew,
            IsTransactional = true,
            IsolationLevel = IsolationLevel.ReadCommitted
        });

        var result = await work();
        await unitOfWork.CompleteAsync();

        return result;
    }

    private async Task<TimeSpan> GetRetryDelayAsync(int attempts)
    {
        var first = await GetSettingAsync(AppSettingNames.OutboxFirstRetryDelaySeconds);
        var max = await GetSettingAsync(AppSettingNames.OutboxMaxRetryDelaySeconds);

        return TimeSpan.FromSeconds(Math.Min(max, first * Math.Pow(2, attempts - 1)));
    }

    private Task<int> GetSettingAsync(string name)
    {
        return _settingManager.GetSettingValueForApplicationAsync<int>(name);
    }

    private static string Describe(Exception exception, string payloadJson)
    {
        var error = $"{exception.GetType().Name}: {exception.Message}".Replace(payloadJson, "[payload]");

        return error.Length <= OutboxMessage.MaxLastErrorLength
            ? error
            : error.Substring(0, OutboxMessage.MaxLastErrorLength);
    }
}
