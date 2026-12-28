using Abp.Configuration;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Configuration;
using Nabda.Data;
using Nabda.Notifications;
using Nabda.Outbox;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>
/// Reminds patients once of a confirmed appointment, about a day before and never at night. Someone who booked, moved or
/// was confirmed less than a day before has just had a message, and gets no other. When a clinic has used up the messages
/// of its plan, its reminders stop, and its other messages go on.
/// </summary>
public class AppointmentReminders : DomainService
{
    /// <summary>Later than this, it is no help any more.</summary>
    private static readonly TimeSpan LatestBeforeStart = TimeSpan.FromHours(2);

    /// <summary>Egypt time.</summary>
    private static readonly (TimeOnly From, TimeOnly To) PoliteHours = (new TimeOnly(9, 0), new TimeOnly(21, 0));

    /// <summary>Counts as the start of an appointment without a time, whose day is all that is known here.</summary>
    private static readonly TimeOnly Noon = new(12, 0);

    private readonly BookingTransaction _transaction;
    private readonly MessageUsage _usage;
    private readonly IOutbox _outbox;
    private readonly IAbpSession _session;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<AppointmentStatusHistory, long> _history;

    private record Candidate(int TenantId, int DoctorId, long Id, DateOnly SessionDate, DateTime Start, DateTime LastTold);

    public AppointmentReminders(
        BookingTransaction transaction,
        MessageUsage usage,
        IOutbox outbox,
        IAbpSession session,
        IRepository<Appointment, long> appointments,
        IRepository<AppointmentStatusHistory, long> history)
    {
        _transaction = transaction;
        _usage = usage;
        _outbox = outbox;
        _session = session;
        _appointments = appointments;
        _history = history;
    }

    /// <summary>Safe to run on several servers at once. One that fails does not stop the rest, and is tried again.</summary>
    /// <returns>How many are on their way.</returns>
    public async Task<int> RunAsync()
    {
        var now = Clock.Now;
        var time = TimeOnly.FromDateTime(EgyptTime.ToLocal(now));
        if (time < PoliteHours.From || time >= PoliteHours.To)
        {
            return 0;
        }

        var count = 0;
        foreach (var clinic in (await FindAsync(now)).GroupBy(c => c.TenantId))
        {
            var left = await GetMessagesLeftAsync(clinic.Key, now);
            if (left <= 0)
            {
                Logger.Warn($"Clinic {clinic.Key} has used the messages of its plan: {clinic.Count()} reminders are not sent.");
                continue;
            }

            foreach (var candidate in clinic.Take(left))
            {
                try
                {
                    count += await RemindAsync(candidate) ? 1 : 0;
                }
                catch (Exception exception)
                {
                    Logger.Error($"The reminder of appointment {candidate.Id} failed.", exception);
                }
            }
        }

        return count;
    }

    private async Task<List<Candidate>> FindAsync(DateTime now)
    {
        var window = TimeSpan.FromHours(
            await SettingManager.GetSettingValueForApplicationAsync<int>(AppSettingNames.BookingReminderHours));
        var today = EgyptTime.Today(now);
        var lastDay = EgyptTime.Today(now + window).AddDays(1);

        using var unitOfWork = UnitOfWorkManager.Begin(new UnitOfWorkOptions { IsTransactional = false });
        using (UnitOfWorkManager.Current.DisableFilter(NabdaDataFilters.ClinicData, AbpDataFilters.MustHaveTenant))
        {
            var history = await _history.GetAllAsync();
            var rows = await (await _appointments.GetAllAsync()).AsNoTracking()
                .Where(a => a.Status == AppointmentStatus.Confirmed && a.RemindedAt == null &&
                            a.LocalDate >= today && a.LocalDate <= lastDay)
                .OrderBy(a => a.StartUtc)
                .Select(a => new
                {
                    a.TenantId, a.DoctorId, a.Id, a.SessionDate, a.LocalDate, a.StartUtc,
                    LastTold = history.Where(h => h.AppointmentId == a.Id).Max(h => (DateTime?)h.CreationTime) ?? a.CreationTime
                })
                .ToListAsync();
            await unitOfWork.CompleteAsync();

            return rows
                // Without a time, today is too late: the session may have started
                .Where(r => r.StartUtc != null || r.LocalDate > today)
                .Select(r => new Candidate(r.TenantId, r.DoctorId, r.Id, r.SessionDate,
                    r.StartUtc ?? EgyptTime.ToUtcBoundary(r.LocalDate.ToDateTime(Noon)), r.LastTold))
                .Where(c => c.Start - window <= now && now <= c.Start - LatestBeforeStart && c.LastTold < c.Start - window)
                .ToList();
        }
    }

    private async Task<int> GetMessagesLeftAsync(int tenantId, DateTime now)
    {
        var today = EgyptTime.Today(now);
        using var unitOfWork = UnitOfWorkManager.Begin(new UnitOfWorkOptions { IsTransactional = false });
        var left = await _usage.GetAllowanceAsync(tenantId) -
                   await _usage.CountAsync(tenantId, new DateOnly(today.Year, today.Month, 1));
        await unitOfWork.CompleteAsync();

        return left;
    }

    /// <summary>Under the booking locks, so another server, the patient or the clinic may have been here first.</summary>
    private async Task<bool> RemindAsync(Candidate candidate)
    {
        using (_session.Use(candidate.TenantId, null))
        {
            return await _transaction.RunAsync(candidate.DoctorId, new[] { candidate.SessionDate }, async context =>
            {
                var appointment = await _appointments.GetAsync(candidate.Id);
                if (appointment.Status != AppointmentStatus.Confirmed || appointment.RemindedAt != null ||
                    appointment.SessionDate != candidate.SessionDate ||
                    appointment.StartUtc != null && appointment.StartUtc != candidate.Start)
                {
                    return false;
                }

                appointment.RemindedAt = context.Now;
                await _outbox.EnqueueAsync(
                    PatientNotification.Type, new PatientNotification.Payload(appointment.Id, PatientMessage.Reminder));

                return true;
            });
        }
    }
}
