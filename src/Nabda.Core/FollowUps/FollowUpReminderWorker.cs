using Abp.Dependency;
using Abp.Threading.BackgroundWorkers;
using Abp.Threading.Timers;
using System.Threading.Tasks;

namespace Nabda.FollowUps;

/// <summary>Only the API adds it to the background workers.</summary>
public class FollowUpReminderWorker : AsyncPeriodicBackgroundWorkerBase, ISingletonDependency
{
    private const int PeriodMilliseconds = 30 * 60 * 1000;

    private readonly IIocResolver _iocResolver;

    public FollowUpReminderWorker(AbpAsyncTimer timer, IIocResolver iocResolver)
        : base(timer)
    {
        _iocResolver = iocResolver;
        Timer.Period = PeriodMilliseconds;
    }

    protected override async Task DoWorkAsync()
    {
        using var reminders = _iocResolver.ResolveAsDisposable<FollowUpReminders>();
        await reminders.Object.RunAsync();
    }
}
