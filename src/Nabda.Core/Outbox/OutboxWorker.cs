using Abp.Dependency;
using Abp.Threading.BackgroundWorkers;
using Abp.Threading.Timers;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Outbox;

/// <summary>
/// Processes the outbox every few seconds. Only the API adds it to the background workers.
/// </summary>
public class OutboxWorker : AsyncPeriodicBackgroundWorkerBase, ISingletonDependency
{
    private const int PeriodMilliseconds = 5000;

    private readonly IIocResolver _iocResolver;
    private readonly CancellationTokenSource _stopping = new();

    public OutboxWorker(AbpAsyncTimer timer, IIocResolver iocResolver)
        : base(timer)
    {
        _iocResolver = iocResolver;
        Timer.Period = PeriodMilliseconds;
    }

    public override void Stop()
    {
        _stopping.Cancel();
        base.Stop();
    }

    protected override async Task DoWorkAsync()
    {
        using var processor = _iocResolver.ResolveAsDisposable<OutboxProcessor>();

        // A full batch means there may be more to do.
        while (!_stopping.IsCancellationRequested
            && await processor.Object.ProcessBatchAsync(_stopping.Token) == OutboxProcessor.BatchSize)
        {
        }
    }
}
