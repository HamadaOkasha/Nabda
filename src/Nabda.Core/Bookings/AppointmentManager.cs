using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>
/// The one place where an appointment is created or changes status, with its history. What takes a time needs a
/// <see cref="BookingContext"/>, which only <see cref="BookingTransaction"/> gives.
/// </summary>
public class AppointmentManager : DomainService
{
    /// <summary>No 0, O, 1 or I, which are read wrongly.</summary>
    private const string NumberCharacters = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    private static readonly AppointmentStatus[] InitialStatuses = { AppointmentStatus.Pending, AppointmentStatus.Confirmed };

    /// <summary>
    /// From a status, to these. The others are final. A rescheduling that moves a confirmed appointment keeps its status
    /// and is not listed. Leaving <see cref="AppointmentStatus.ReschedulingPending"/> for Confirmed takes a time again, so
    /// only <see cref="ConfirmRescheduledAsync"/> does it.
    /// </summary>
    private static readonly IReadOnlyDictionary<AppointmentStatus, AppointmentStatus[]> Transitions =
        new Dictionary<AppointmentStatus, AppointmentStatus[]>
        {
            [AppointmentStatus.Pending] = new[]
            {
                AppointmentStatus.Confirmed, AppointmentStatus.ReschedulingPending,
                AppointmentStatus.CancelledByDoctor, AppointmentStatus.CancelledByPatient
            },
            [AppointmentStatus.Confirmed] = new[]
            {
                AppointmentStatus.Completed, AppointmentStatus.NoShow, AppointmentStatus.ReschedulingPending,
                AppointmentStatus.CancelledByDoctor, AppointmentStatus.CancelledByPatient
            },
            [AppointmentStatus.ReschedulingPending] = new[]
            {
                AppointmentStatus.Confirmed, AppointmentStatus.CancelledByDoctor, AppointmentStatus.CancelledByPatient
            }
        };

    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<AppointmentStatusHistory, long> _history;
    private readonly BookedSlotGuard _guard;

    public AppointmentManager(
        IRepository<Appointment, long> appointments,
        IRepository<AppointmentStatusHistory, long> history,
        BookedSlotGuard guard)
    {
        _appointments = appointments;
        _history = history;
        _guard = guard;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public static bool CanChange(AppointmentStatus from, AppointmentStatus to)
    {
        return Transitions.TryGetValue(from, out var allowed) && allowed.Contains(to);
    }

    /// <summary>
    /// Saves a new appointment of the context's clinic with its number and first history entry, if its time is free.
    /// </summary>
    public Task CreateAsync(
        BookingContext context, Appointment appointment, AppointmentActor actor, string reason = null)
    {
        return CreateAsync(context, appointment, actor, reason, convertedHoldId: null);
    }

    internal async Task CreateAsync(
        BookingContext context, Appointment appointment, AppointmentActor actor, string reason, long? convertedHoldId)
    {
        CheckInitial(appointment.Status);
        await _guard.AcceptAsync(context, appointment, convertedHoldId);

        appointment.Number ??= RandomNumberGenerator.GetString(NumberCharacters, Appointment.NumberLength);
        await _appointments.InsertAndGetIdAsync(appointment);
        await AddHistoryAsync(appointment, AppointmentAction.Created, null, actor, reason);
    }

    /// <summary>The appointment must be tracked by the current unit of work.</summary>
    public async Task ChangeStatusAsync(
        Appointment appointment, AppointmentStatus to, AppointmentActor actor, string reason = null)
    {
        var from = appointment.Status;
        if (!CanChange(from, to) ||
            from == AppointmentStatus.ReschedulingPending && to == AppointmentStatus.Confirmed)
        {
            throw NotAllowed();
        }

        await SetStatusAsync(appointment, to, actor, reason);
    }

    /// <summary>
    /// Confirms an appointment that was waiting to be rescheduled, at the time it now has, if that time is free.
    /// </summary>
    /// <param name="to">Pending for one that still waits for the clinic or its deposit.</param>
    public async Task ConfirmRescheduledAsync(
        BookingContext context, long appointmentId, AppointmentActor actor, string reason = null,
        AppointmentStatus to = AppointmentStatus.Confirmed)
    {
        var doctorId = context.DoctorId;
        var appointment = await (await _appointments.GetAllAsync())
            .FirstOrDefaultAsync(a => a.Id == appointmentId && a.DoctorId == doctorId)
            ?? throw new EntityNotFoundException(typeof(Appointment), appointmentId);

        context.RequireLocked(appointment.SessionDate, appointment.StartUtc, appointment.BlockedUntilUtc);
        if (appointment.Status != AppointmentStatus.ReschedulingPending)
        {
            throw NotAllowed();
        }

        CheckInitial(to);
        await _guard.RequireFreeAsync(context, appointment, appointmentId: appointment.Id);
        await SetStatusAsync(appointment, to, actor, reason);
    }

    /// <summary>
    /// The patient came after all, and takes their time again if it is still free. The appointment must be tracked by the
    /// current unit of work.
    /// </summary>
    internal async Task CorrectNoShowAsync(BookingContext context, Appointment appointment, AppointmentActor actor)
    {
        context.RequireLocked(appointment.SessionDate, appointment.StartUtc, appointment.BlockedUntilUtc);
        if (appointment.Status != AppointmentStatus.NoShow)
        {
            throw NotAllowed();
        }

        await _guard.RequireFreeAsync(context, appointment, appointmentId: appointment.Id);
        await SetStatusAsync(appointment, AppointmentStatus.Confirmed, actor, null);
    }

    /// <summary>
    /// Moves an appointment, which the current unit of work tracks and which already has its new time, if that time is
    /// free. It keeps its status and its price, but one that had lost its time is confirmed.
    /// </summary>
    /// <param name="resumeStatus">For one that had lost its time and was not confirmed before.</param>
    /// <param name="countsMove">False if the doctor was away, so that the patient can still move it once themselves.</param>
    internal async Task RescheduleAsync(
        BookingContext context, Appointment appointment, DateTime? oldStart, AppointmentActor actor,
        AppointmentStatus resumeStatus = AppointmentStatus.Confirmed, bool countsMove = true)
    {
        CheckInitial(resumeStatus);
        context.RequireLocked(appointment.SessionDate, appointment.StartUtc, appointment.BlockedUntilUtc);
        await _guard.RequireFreeAsync(context, appointment, appointmentId: appointment.Id);

        var from = appointment.Status;
        if (from == AppointmentStatus.ReschedulingPending)
        {
            appointment.Status = resumeStatus;
        }

        appointment.RescheduleCount += countsMove ? 1 : 0;
        appointment.RemindedAt = null;
        appointment.ContactedAt = null;
        appointment.ContactedByUserId = null;
        await AddHistoryAsync(
            appointment, AppointmentAction.Rescheduled, from, actor, null, oldStart, appointment.StartUtc);
    }

    private Task SetStatusAsync(Appointment appointment, AppointmentStatus to, AppointmentActor actor, string reason)
    {
        var from = appointment.Status;
        appointment.Status = to;

        return AddHistoryAsync(appointment, AppointmentAction.StatusChanged, from, actor, reason);
    }

    private Task AddHistoryAsync(
        Appointment appointment, AppointmentAction action, AppointmentStatus? from, AppointmentActor actor, string reason,
        DateTime? oldStart = null, DateTime? newStart = null)
    {
        return _history.InsertAsync(new AppointmentStatusHistory
        {
            TenantId = appointment.TenantId,
            AppointmentId = appointment.Id,
            Action = action,
            FromStatus = from,
            ToStatus = appointment.Status,
            OldStart = oldStart,
            NewStart = newStart,
            ActorType = actor,
            Reason = reason
        });
    }

    private void CheckInitial(AppointmentStatus status)
    {
        if (!InitialStatuses.Contains(status))
        {
            throw NotAllowed();
        }
    }

    private UserFriendlyException NotAllowed()
    {
        return new UserFriendlyException(L("AppointmentStatusChangeNotAllowed"));
    }
}
