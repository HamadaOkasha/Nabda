using Abp;
using Abp.Dependency;
using Abp.Domain.Uow;
using Abp.Timing;
using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nabda.Outbox;

public interface IOutbox
{
    /// <summary>
    /// Adds a message to the current transaction, so that it is handled only if the transaction commits.
    /// </summary>
    /// <param name="eventType">Selects the <see cref="IOutboxHandler"/>.</param>
    /// <param name="payload">Serialized to JSON. Put IDs only in it.</param>
    Task EnqueueAsync(string eventType, object payload);
}

public class Outbox : IOutbox, ITransientDependency
{
    private readonly IOutboxMessageRepository _messages;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public Outbox(IOutboxMessageRepository messages, IUnitOfWorkManager unitOfWorkManager)
    {
        _messages = messages;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public async Task EnqueueAsync(string eventType, object payload)
    {
        Check.NotNullOrWhiteSpace(eventType, nameof(eventType));
        Check.NotNull(payload, nameof(payload));

        var unitOfWork = _unitOfWorkManager.Current;
        if (unitOfWork?.Options.IsTransactional != true)
        {
            throw new InvalidOperationException("Outbox messages can only be added in a transactional unit of work.");
        }

        await _messages.InsertAsync(new OutboxMessage
        {
            TenantId = unitOfWork.GetTenantId(),
            EventType = eventType,
            PayloadJson = JsonSerializer.Serialize(payload),
            NextAttemptAt = Clock.Now
        });
    }
}
