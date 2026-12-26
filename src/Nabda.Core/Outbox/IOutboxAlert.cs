using Abp.Dependency;
using Castle.Core.Logging;
using System.Threading.Tasks;

namespace Nabda.Outbox;

/// <summary>Told once about each message that has failed for the last time.</summary>
public interface IOutboxAlert
{
    Task MessageFailedAsync(long messageId, string eventType);
}

public class LogOutboxAlert : IOutboxAlert, ITransientDependency
{
    public ILogger Logger { get; set; } = NullLogger.Instance;

    public Task MessageFailedAsync(long messageId, string eventType)
    {
        Logger.Error($"Outbox message {messageId} ({eventType}) failed and will not be retried.");
        return Task.CompletedTask;
    }
}
