using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>The one place where an appointment is created or changes status, with its history.</summary>
public class AppointmentManager : DomainService
{
    /// <summary>No 0, O, 1 or I, which are read wrongly.</summary>
    private const string NumberCharacters = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    private static readonly AppointmentStatus[] InitialStatuses = { AppointmentStatus.Pending, AppointmentStatus.Confirmed };

    /// <summary>
    /// From a status, to these. The others are final. A rescheduling that moves a confirmed appointment keeps its status
    /// and is not listed. Leaving <see cref="AppointmentStatus.ReschedulingPending"/> for Confirmed takes a time again, so
    /// it belongs inside <see cref="BookingTransaction"/>.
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

    public AppointmentManager(
        IRepository<Appointment, long> appointments,
        IRepository<AppointmentStatusHistory, long> history)
    {
        _appointments = appointments;
        _history = history;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public static bool CanChange(AppointmentStatus from, AppointmentStatus to)
    {
        return Transitions.TryGetValue(from, out var allowed) && allowed.Contains(to);
    }

    /// <summary>
    /// Saves a new appointment with its number and first history entry. It does not check that the time is free: call
    /// it inside <see cref="BookingTransaction"/>.
    /// </summary>
    public async Task CreateAsync(Appointment appointment, AppointmentActor actor, string reason = null)
    {
        if (!InitialStatuses.Contains(appointment.Status))
        {
            throw NotAllowed();
        }

        appointment.Number ??= RandomNumberGenerator.GetString(NumberCharacters, Appointment.NumberLength);
        await _appointments.InsertAndGetIdAsync(appointment);
        await AddHistoryAsync(appointment, AppointmentAction.Created, null, actor, reason);
    }

    /// <summary>The appointment must be tracked by the current unit of work.</summary>
    public async Task ChangeStatusAsync(
        Appointment appointment, AppointmentStatus to, AppointmentActor actor, string reason = null)
    {
        var from = appointment.Status;
        if (!CanChange(from, to))
        {
            throw NotAllowed();
        }

        appointment.Status = to;
        await AddHistoryAsync(appointment, AppointmentAction.StatusChanged, from, actor, reason);
    }

    private Task AddHistoryAsync(
        Appointment appointment, AppointmentAction action, AppointmentStatus? from, AppointmentActor actor, string reason)
    {
        return _history.InsertAsync(new AppointmentStatusHistory
        {
            TenantId = appointment.TenantId,
            AppointmentId = appointment.Id,
            Action = action,
            FromStatus = from,
            ToStatus = appointment.Status,
            ActorType = actor,
            Reason = reason
        });
    }

    private UserFriendlyException NotAllowed()
    {
        return new UserFriendlyException(L("AppointmentStatusChangeNotAllowed"));
    }
}
