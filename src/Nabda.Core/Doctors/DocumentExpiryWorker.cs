using Abp.Dependency;
using Abp.Threading.BackgroundWorkers;
using Abp.Threading.Timers;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>
/// Looks for expiring documents every hour, so that a restart at midnight misses no day. Only the API adds it to the
/// background workers.
/// </summary>
public class DocumentExpiryWorker : AsyncPeriodicBackgroundWorkerBase, ISingletonDependency
{
    private const int PeriodMilliseconds = 60 * 60 * 1000;

    private readonly IIocResolver _iocResolver;

    public DocumentExpiryWorker(AbpAsyncTimer timer, IIocResolver iocResolver)
        : base(timer)
    {
        _iocResolver = iocResolver;
        Timer.Period = PeriodMilliseconds;
        Timer.RunOnStart = true;
    }

    protected override async Task DoWorkAsync()
    {
        using var manager = _iocResolver.ResolveAsDisposable<DocumentExpiryManager>();
        await manager.Object.RunAsync();
    }
}
