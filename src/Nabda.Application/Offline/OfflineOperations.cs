using Abp;
using Abp.Dependency;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Auditing;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Medical;
using Nabda.Offline.Dto;
using Nabda.Patients;
using Nabda.Payments;
using Nabda.Queue;
using Nabda.Services;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Offline;

/// <param name="DoctorId">Of the clinic.</param>
/// <param name="IsDoctor">The user is that doctor.</param>
public record OfflineUser(int DoctorId, bool IsDoctor);

/// <summary>
/// Does again what was done offline, with the rules and the managers of the work online. It opens its own transactions, so
/// call it without a unit of work. The caller has checked the permission.
/// </summary>
public class OfflineOperations : DomainService, ITransientDependency
{
    /// <summary>What a device sends, and what is kept of a conflict.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly BookingTransaction _transaction;
    private readonly QueueManager _queue;
    private readonly BookingManager _bookings;
    private readonly AppointmentPaymentManager _payments;
    private readonly MedicalVisitManager _visits;
    private readonly MedicalPlan _plan;
    private readonly SensitiveAccessRecorder _recorder;
    private readonly IRepository<QueueEntry, long> _entries;
    private readonly IRepository<Appointment, long> _appointments;

    public OfflineOperations(
        BookingTransaction transaction,
        QueueManager queue,
        BookingManager bookings,
        AppointmentPaymentManager payments,
        MedicalVisitManager visits,
        MedicalPlan plan,
        SensitiveAccessRecorder recorder,
        IRepository<QueueEntry, long> entries,
        IRepository<Appointment, long> appointments)
    {
        _transaction = transaction;
        _queue = queue;
        _bookings = bookings;
        _payments = payments;
        _visits = visits;
        _plan = plan;
        _recorder = recorder;
        _entries = entries;
        _appointments = appointments;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public static OfflineOperationDto Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<OfflineOperationDto>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string Write(OfflineOperationDto operation) => JsonSerializer.Serialize(operation, Json);

    public static string GetPermission(OfflineOperationType type)
    {
        return type switch
        {
            OfflineOperationType.Book => PermissionNames.Clinic_Appointments_Create,
            OfflineOperationType.CashPayment => PermissionNames.Clinic_Payments_Verify,
            OfflineOperationType.SaveVisit => PermissionNames.Clinic_Medical_Edit,
            _ => PermissionNames.Clinic_Queue
        };
    }

    /// <summary>The visit and what is written about it are the doctor's, everything else is the reception's too.</summary>
    public static bool IsForDoctor(OfflineOperationType type)
    {
        return type is OfflineOperationType.Start or OfflineOperationType.Finish or OfflineOperationType.SaveVisit;
    }

    /// <summary>Whether it has what its type needs, within the limits of the same work online.</summary>
    public static bool IsValid(OfflineOperationDto operation)
    {
        var hasAppointment = operation.AppointmentId != null ^ operation.BookingOperationId != null;

        return IsWithinLimits(operation) && operation.Type switch
        {
            OfflineOperationType.Book => IsWithinLimits(operation.Booking) &&
                operation.Booking.StartUtc?.Kind is null or DateTimeKind.Utc &&
                !(operation.Booking.IsWalkIn && operation.Booking.StartUtc != null),
            OfflineOperationType.CheckIn => hasAppointment && operation.QueueNumber != null &&
                operation.ScheduleSessionId != null && operation.SessionDate != null,
            OfflineOperationType.Start =>
                hasAppointment && operation.ScheduleSessionId != null && operation.SessionDate != null,
            OfflineOperationType.CashPayment => hasAppointment && operation.Amount != null,
            OfflineOperationType.SaveVisit => hasAppointment && IsWithinLimits(operation.Visit) &&
                (operation.Visit.Medicines ?? new()).All(IsWithinLimits),
            _ => hasAppointment
        };
    }

    /// <param name="at">When it was done.</param>
    /// <param name="onlyClinicPlaces">See <see cref="Replay.OnlyClinicPlaces"/>.</param>
    /// <param name="save">Runs in the transaction of the change, with the appointment it was about.</param>
    /// <exception cref="UserFriendlyException">A rule of the clinic refused it. Nothing was changed.</exception>
    public async Task RunAsync(
        OfflineOperationDto operation, long? appointmentId, OfflineUser user, DateTime at, bool onlyClinicPlaces,
        Func<long, SyncReason, Task> save)
    {
        if (operation.Type == OfflineOperationType.Book)
        {
            await BookAsync(operation, user, at, onlyClinicPlaces, save);
            return;
        }

        var id = appointmentId.Value;
        var replay = new Replay(at, SaveResult: _ => save(id, SyncReason.None));
        switch (operation.Type)
        {
            case OfflineOperationType.CheckIn:
                await RequireSessionAsync(operation, id);
                await _transaction.ReplayAsync(
                    replay, () => _queue.CheckInAsync(user.DoctorId, id, operation.QueueNumber));
                break;
            case OfflineOperationType.CashPayment:
                var isSaved = false;
                await _transaction.ReplayAsync(
                    replay with
                    {
                        SaveResult = async _ =>
                        {
                            await save(id, SyncReason.None);
                            isSaved = true;
                        }
                    },
                    () => DoAsync(() => _payments.RecordAsync(
                        operation.Id, id, new PaidMoney(ClinicPaymentMethod.Cash, operation.Amount.Value, null))));
                if (!isSaved)
                {
                    await InTransactionAsync(() => save(id, SyncReason.None)); // Recorded before, under the same key
                }

                break;
            case OfflineOperationType.SaveVisit:
                await InTransactionAsync(async () =>
                {
                    await _plan.RequireRecordsAsync();
                    var visit = await _visits.SaveAsync(id, operation.Visit.VersionNumber, ToText(operation.Visit));
                    await _recorder.RecordAsync(nameof(MedicalVisit), visit.Id, SensitiveAccessLog.Update, at);
                    await save(id, SyncReason.None);
                });
                break;
            case OfflineOperationType.RecordViewed:
                await InTransactionAsync(async () =>
                {
                    var patientId = (await _appointments.GetAsync(id)).TenantPatientId;
                    await _recorder.RecordAsync(nameof(MedicalRecord), patientId, SensitiveAccessLog.View, at);
                    await save(id, SyncReason.None);
                });
                break;
            default:
                await ChangeQueueAsync(operation, id, user, replay, save);
                break;
        }
    }

    /// <summary>One transaction of its own, for what does not touch the times of the doctor.</summary>
    public async Task InTransactionAsync(Func<Task> work)
    {
        using var unitOfWork = UnitOfWorkManager.Begin(TransactionScopeOption.RequiresNew);
        await work();
        await unitOfWork.CompleteAsync();
    }

    public static MedicalVisitText ToText(OfflineVisitDto visit)
    {
        return new MedicalVisitText(
            visit.Complaint, visit.Diagnosis, visit.Notes, visit.Treatment,
            visit.Medicines?.ConvertAll(m => new Medicine(m.Name, m.Instructions)),
            visit.Recommendations, visit.RecommendedFollowUpDate);
    }

    private async Task BookAsync(
        OfflineOperationDto operation, OfflineUser user, DateTime at, bool onlyClinicPlaces,
        Func<long, SyncReason, Task> save)
    {
        var booking = operation.Booking;
        var isSaved = false;
        var replay = new Replay(at, onlyClinicPlaces, async number =>
        {
            await save(await FindAppointmentAsync((string)number), SyncReason.None);
            isSaved = true;
        });
        var booked = await _transaction.ReplayAsync(replay, () => _bookings.BookByClinicAsync(
            operation.Id,
            new SlotChoice(
                user.DoctorId, booking.BranchId, booking.ServiceId, booking.ScheduleSessionId, booking.SessionDate.Value,
                booking.StartUtc),
            booking.IsWalkIn,
            booking.PhoneNumber,
            new PatientDetails(
                booking.FullName, booking.ConsentVersion, booking.Language,
                new PatientAnswers(booking.Age, booking.Gender, booking.HasReferral)),
            ConsentChannel.Paper));
        if (!isSaved)
        {
            // The device had sent this booking while it was still online, and never got the answer
            await InTransactionAsync(async () => await save(await FindAppointmentAsync(booked), SyncReason.None));
        }
    }

    private async Task ChangeQueueAsync(
        OfflineOperationDto operation, long appointmentId, OfflineUser user, Replay replay,
        Func<long, SyncReason, Task> save)
    {
        var (type, doctorId) = (operation.Type, user.DoctorId);
        var entry = await FindEntryAsync(appointmentId);
        if (entry == null && type == OfflineOperationType.Start)
        {
            // The reception was offline too, so nobody has said yet that the patient is here
            await RequireSessionAsync(operation, appointmentId);
            await _transaction.ReplayAsync(
                replay with { SaveResult = null }, () => _queue.CheckInAsync(doctorId, appointmentId));
            entry = await FindEntryAsync(appointmentId);
        }

        if (entry == null)
        {
            throw new UserFriendlyException(L("SyncNotCheckedIn"));
        }

        if (!user.IsDoctor && entry.Status is QueueStatus.InConsultation or QueueStatus.Completed)
        {
            // The doctor's device was in contact first: the patient has been seen since
            await InTransactionAsync(() => save(appointmentId, SyncReason.Superseded));
            return;
        }

        await _transaction.ReplayAsync(replay, () => DoAsync(() => type switch
        {
            OfflineOperationType.Call => _queue.CallAsync(doctorId, entry.Id),
            OfflineOperationType.Skip => _queue.SkipAsync(doctorId, entry.Id),
            OfflineOperationType.Leave => _queue.LeaveAsync(doctorId, entry.Id),
            OfflineOperationType.ReturnToWaiting => _queue.ReturnToWaitingAsync(doctorId, entry.Id),
            OfflineOperationType.SetUrgent => _queue.SetUrgentAsync(doctorId, entry.Id, operation.UrgentReason),
            OfflineOperationType.Start => _queue.StartAsync(doctorId, entry.Id),
            OfflineOperationType.Finish => _queue.FinishAsync(doctorId, entry.Id),
            _ => throw new AbpException($"{type} is not a step of the queue.")
        }));
    }

    /// <summary>The appointment may have been moved to another day while the patient was on the way.</summary>
    private async Task RequireSessionAsync(OfflineOperationDto operation, long appointmentId)
    {
        var appointment = await _transaction.ReadAsync(() => _appointments.GetAsync(appointmentId));
        if (appointment.ScheduleSessionId != operation.ScheduleSessionId ||
            appointment.SessionDate != operation.SessionDate)
        {
            throw new UserFriendlyException(L("SyncAppointmentMoved"));
        }
    }

    private Task<QueueEntry> FindEntryAsync(long appointmentId)
    {
        return _transaction.ReadAsync(async () => await (await _entries.GetAllAsync()).AsNoTracking()
            .FirstOrDefaultAsync(e => e.AppointmentId == appointmentId));
    }

    private async Task<long> FindAppointmentAsync(string number)
    {
        return await (await _appointments.GetAllAsync()).Where(a => a.Number == number).Select(a => a.Id).SingleAsync();
    }

    private static async Task<bool> DoAsync(Func<Task> work)
    {
        await work();
        return true;
    }

    private static bool IsWithinLimits(object input)
    {
        return input != null &&
               Validator.TryValidateObject(input, new ValidationContext(input), new List<ValidationResult>(), true);
    }
}
