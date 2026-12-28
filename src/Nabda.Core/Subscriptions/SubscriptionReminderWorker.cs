using Abp.Dependency;
using Abp.Threading.BackgroundWorkers;
using Abp.Threading.Timers;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

/// <summary>
/// Looks for subscriptions that end soon every hour, so that a restart at midnight misses no day. Only the API adds it to the
/// background workers.
/// </summary>
public class SubscriptionReminderWorker : AsyncPeriodicBackgroundWorkerBase, ISingletonDependency
{
    private const int PeriodMilliseconds = 60 * 60 * 1000;

    private readonly IIocResolver _iocResolver;

    public SubscriptionReminderWorker(AbpAsyncTimer timer, IIocResolver iocResolver)
        : base(timer)
    {
        _iocResolver = iocResolver;
        Timer.Period = PeriodMilliseconds;
        Timer.RunOnStart = true;
    }

    protected override async Task DoWorkAsync()
    {
        using var manager = _iocResolver.ResolveAsDisposable<SubscriptionReminderManager>();
        await manager.Object.RunAsync();
    }
}
