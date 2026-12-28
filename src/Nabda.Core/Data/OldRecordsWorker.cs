using Abp.Dependency;
using Abp.Threading.BackgroundWorkers;
using Abp.Threading.Timers;
using System.Threading.Tasks;

namespace Nabda.Data;

/// <summary>
/// Runs at the start and once a day after that. Only the API adds it to the background workers.
/// </summary>
public class OldRecordsWorker : AsyncPeriodicBackgroundWorkerBase, ISingletonDependency
{
    private const int PeriodMilliseconds = 24 * 60 * 60 * 1000;

    private readonly IIocResolver _iocResolver;

    public OldRecordsWorker(AbpAsyncTimer timer, IIocResolver iocResolver)
        : base(timer)
    {
        _iocResolver = iocResolver;
        Timer.Period = PeriodMilliseconds;
        Timer.RunOnStart = true;
    }

    protected override async Task DoWorkAsync()
    {
        using var manager = _iocResolver.ResolveAsDisposable<OldRecordsCleaner>();
        await manager.Object.RunAsync();
    }
}
