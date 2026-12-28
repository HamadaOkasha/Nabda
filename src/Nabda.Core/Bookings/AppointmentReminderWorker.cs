using Abp.Dependency;
using Abp.Threading.BackgroundWorkers;
using Abp.Threading.Timers;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>Only the API adds it to the background workers.</summary>
public class AppointmentReminderWorker : AsyncPeriodicBackgroundWorkerBase, ISingletonDependency
{
    private const int PeriodMilliseconds = 10 * 60 * 1000;

    private readonly IIocResolver _iocResolver;

    public AppointmentReminderWorker(AbpAsyncTimer timer, IIocResolver iocResolver)
        : base(timer)
    {
        _iocResolver = iocResolver;
        Timer.Period = PeriodMilliseconds;
    }

    protected override async Task DoWorkAsync()
    {
        using var reminders = _iocResolver.ResolveAsDisposable<AppointmentReminders>();
        await reminders.Object.RunAsync();
    }
}
