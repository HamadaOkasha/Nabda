using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Data;
using Nabda.Locking;
using Nabda.Medical;
using Nabda.Notifications;
using Nabda.Outbox;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.FollowUps;

/// <summary>
/// Reminds a patient once of a follow-up that they have not booked: a few days before the date that the doctor advised,
/// or before the last day. Like <see cref="AppointmentReminders"/> never at night, and not when the clinic has used up the
/// messages of its plan.
/// </summary>
public class FollowUpReminders : DomainService
{
    public const int DaysBefore = 3;

    private readonly MessageUsage _usage;
    private readonly IOutbox _outbox;
    private readonly IAppLock _appLock;
    private readonly IAbpSession _session;
    private readonly FollowUpManager _followUps;
    private readonly IRepository<FollowUpEntitlement, long> _entitlements;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<MedicalVisit, long> _visits;

    public FollowUpReminders(
        MessageUsage usage,
        IOutbox outbox,
        IAppLock appLock,
        IAbpSession session,
        FollowUpManager followUps,
        IRepository<FollowUpEntitlement, long> entitlements,
        IRepository<Appointment, long> appointments,
        IRepository<MedicalVisit, long> visits)
    {
        _usage = usage;
        _outbox = outbox;
        _appLock = appLock;
        _session = session;
        _followUps = followUps;
        _entitlements = entitlements;
        _appointments = appointments;
        _visits = visits;
    }

    /// <summary>Safe to run on several servers at once. One that fails does not stop the rest, and is tried again.</summary>
    /// <returns>How many are on their way.</returns>
    public async Task<int> RunAsync()
    {
        var now = Clock.Now;
        if (!AppointmentReminders.IsPolite(now))
        {
            return 0;
        }

        var count = 0;
        foreach (var clinic in (await FindAsync(EgyptTime.Today(now))).GroupBy(c => c.TenantId, c => c.AppointmentId))
        {
            var left = await _usage.CountLeftAsync(clinic.Key, now);
            foreach (var id in clinic)
            {
                if (left <= 0)
                {
                    break;
                }

                try
                {
                    if (await RemindAsync(clinic.Key, id, now))
                    {
                        count++;
                        left--;
                    }
                }
                catch (Exception exception)
                {
                    Logger.Error($"The follow-up reminder of appointment {id} failed.", exception);
                }
            }
        }

        return count;
    }

    private async Task<List<(int TenantId, long AppointmentId)>> FindAsync(DateOnly today)
    {
        var dueBy = today.AddDays(DaysBefore);
        using var unitOfWork = UnitOfWorkManager.Begin(new UnitOfWorkOptions { IsTransactional = false });
        using (UnitOfWorkManager.Current.DisableFilter(NabdaDataFilters.ClinicData, AbpDataFilters.MustHaveTenant))
        {
            var appointments = await _appointments.GetAllAsync();
            var visits = await _visits.GetAllAsync();
            var rows = await (
                    from right in await _entitlements.GetAllAsync()
                    join visit in appointments on right.OriginalAppointmentId equals visit.Id
                    where right.CompletedOn < today && right.ValidUntil > today && visit.FollowUpRemindedAt == null &&
                          (right.ValidUntil <= dueBy ||
                           visits.Any(v => v.AppointmentId == visit.Id && v.RecommendedFollowUpDate <= dueBy)) &&
                          !appointments.Any(a => a.OriginalAppointmentId == visit.Id &&
                                                 a.Status != AppointmentStatus.CancelledByDoctor &&
                                                 a.Status != AppointmentStatus.CancelledByPatient)
                    orderby right.ValidUntil
                    select new { right.TenantId, visit.Id })
                .ToListAsync();
            await unitOfWork.CompleteAsync();

            return rows.ConvertAll(r => (r.TenantId, r.Id));
        }
    }

    /// <summary>Under the lock of booking it, so another server or the patient may have been here first.</summary>
    private async Task<bool> RemindAsync(int tenantId, long appointmentId, DateTime now)
    {
        using var clinic = _session.Use(tenantId, null);
        using var unitOfWork = UnitOfWorkManager.Begin();
        await _appLock.AcquireAsync(AppLockNames.FollowUp(appointmentId), BookingTransaction.LockTimeout);
        var visit = await _appointments.GetAsync(appointmentId);
        if (visit.FollowUpRemindedAt != null || !await _followUps.CanRemindAsync(visit))
        {
            return false;
        }

        visit.FollowUpRemindedAt = now;
        await _outbox.EnqueueAsync(
            PatientNotification.Type, new PatientNotification.Payload(appointmentId, PatientMessage.FollowUpReminder));
        await unitOfWork.CompleteAsync();

        return true;
    }
}
