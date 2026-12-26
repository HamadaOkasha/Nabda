using Abp.Dependency;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Outbox;

/// <summary>
/// Handles one event type. Classes that implement this are registered automatically.
/// </summary>
public interface IOutboxHandler : ITransientDependency
{
    string EventType { get; }

    /// <summary>
    /// Runs with the tenant of the message, in a unit of work without a transaction. Throw to retry later.
    /// Pass <paramref name="cancellationToken"/> on: it is cancelled at shutdown and after
    /// <see cref="OutboxProcessor.HandlerTimeout"/>.
    /// The same message can arrive again, so use <paramref name="messageId"/> to avoid repeating its effect.
    /// </summary>
    Task HandleAsync(long messageId, string payloadJson, CancellationToken cancellationToken);
}
