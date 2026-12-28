using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Doctors;
using Nabda.Outbox;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Subscriptions;

/// <summary>
/// Tells doctors that their paid time is about to end, once for each <see cref="SubscriptionThreshold"/>, and when it has.
/// It changes nothing else: bookings stop by the date alone.
/// </summary>
public class SubscriptionReminderManager : DomainService
{
    /// <summary>A clinic that left long ago hears nothing.</summary>
    private const int MaxDaysAfterEnd = 7;

    private readonly DoctorApplicationManager _applicationManager;
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<Subscription> _subscriptions;
    private readonly IRepository<SubscriptionReminder, long> _reminders;
    private readonly IOutbox _outbox;

    public SubscriptionReminderManager(
        DoctorApplicationManager applicationManager,
        IRepository<Doctor> doctors,
        IRepository<Subscription> subscriptions,
        IRepository<SubscriptionReminder, long> reminders,
        IOutbox outbox)
    {
        _applicationManager = applicationManager;
        _doctors = doctors;
        _subscriptions = subscriptions;
        _reminders = reminders;
        _outbox = outbox;
    }

    /// <summary>The nearest one that has been reached: after days without a run, the earlier ones are not sent.</summary>
    public static SubscriptionThreshold? GetThreshold(DateOnly periodEnd, DateOnly today)
    {
        var daysLeft = periodEnd.DayNumber - today.DayNumber;

        return daysLeft switch
        {
            < -MaxDaysAfterEnd => null,
            < 0 => SubscriptionThreshold.Ended,
            <= (int)SubscriptionThreshold.TwoDays => SubscriptionThreshold.TwoDays,
            <= (int)SubscriptionThreshold.SevenDays => SubscriptionThreshold.SevenDays,
            _ => null
        };
    }

    /// <summary>Safe to run on several servers at once, and again after a failure. One bad row does not stop the rest.</summary>
    public async Task RunAsync()
    {
        var today = EgyptTime.Today(Clock.Now);
        foreach (var (subscriptionId, doctorId) in await FindAsync(today))
        {
            try
            {
                // Under the doctor's lock, as a renewal is
                await _applicationManager.ChangeForReviewAsync(doctorId, async (doctor, _) =>
                {
                    await HandleAsync(doctor, subscriptionId, today);
                    return true;
                });
            }
            catch (Exception exception)
            {
                Logger.Error($"The reminder of subscription {subscriptionId} could not be sent.", exception);
            }
        }
    }

    private async Task<List<(int SubscriptionId, int DoctorId)>> FindAsync(DateOnly today)
    {
        using var unitOfWork = UnitOfWorkManager.Begin(TransactionScopeOption.RequiresNew);

        var first = today.AddDays(-MaxDaysAfterEnd);
        var last = today.AddDays((int)SubscriptionThreshold.SevenDays);
        var found = await (
                from s in _subscriptions.GetAll()
                join d in _doctors.GetAll() on s.TenantId equals d.TenantId
                where s.State == SubscriptionState.Active && s.PeriodEnd >= first && s.PeriodEnd <= last
                      && d.AccountStatus == AccountStatus.Active
                select new
                {
                    s.Id,
                    DoctorId = d.Id,
                    s.PeriodEnd,
                    Sent = _reminders.GetAll().Where(r => r.SubscriptionId == s.Id && r.PeriodEnd == s.PeriodEnd)
                        .Select(r => r.Threshold).ToList()
                })
            .ToListAsync();
        await unitOfWork.CompleteAsync();

        return found
            .Where(s => !s.Sent.Contains(GetThreshold(s.PeriodEnd.Value, today).Value))
            .Select(s => (s.Id, s.DoctorId))
            .ToList();
    }

    /// <summary>Another server or a renewal may have been here first, so everything is read again.</summary>
    private async Task HandleAsync(Doctor doctor, int subscriptionId, DateOnly today)
    {
        var subscription = await _subscriptions.GetAsync(subscriptionId);
        var end = subscription.PeriodEnd.Value;
        var threshold = GetThreshold(end, today);
        if (threshold == null || doctor.AccountStatus != AccountStatus.Active ||
            await _reminders.GetAll().AnyAsync(r =>
                r.SubscriptionId == subscriptionId && r.PeriodEnd == end && r.Threshold == threshold))
        {
            return;
        }

        await _reminders.InsertAsync(new SubscriptionReminder
        {
            SubscriptionId = subscriptionId, PeriodEnd = end, Threshold = threshold.Value
        });
        var message = threshold == SubscriptionThreshold.Ended
            ? DoctorMessage.SubscriptionEnded
            : DoctorMessage.SubscriptionEnding;
        await _outbox.EnqueueAsync(
            DoctorNotification.Type, new DoctorNotification.Payload(doctor.Id, message, null, end));
    }
}
