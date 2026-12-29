using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Linq.Extensions;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Auditing;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Medical;
using Nabda.Medical.Dto;
using Nabda.Offline.Dto;
using Nabda.Patients;
using Nabda.Scheduling;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Offline;

/// <summary>
/// What was done offline and could not be applied. Nothing disappears by itself: someone who may do the work applies it,
/// or says why not. Notes about a visit are for the doctor only.
/// </summary>
[AbpAuthorize(PermissionNames.Clinic_Queue, PermissionNames.Clinic_Appointments_View)]
[DisableAuditing]
public class SyncConflictAppService : NabdaAppServiceBase, ISyncConflictAppService
{
    private readonly OfflineOperations _operations;
    private readonly OfflineSync _sync;
    private readonly BookingTransaction _transaction;
    private readonly BookingManager _bookings;
    private readonly MedicalVisitManager _visitManager;
    private readonly MedicalVisitReader _visits;
    private readonly DoctorAccess _doctorAccess;
    private readonly SensitiveAccessRecorder _recorder;
    private readonly ClinicPatients _patients;
    private readonly MedicalAuthors _names;
    private readonly IRepository<SyncConflict, long> _conflicts;
    private readonly IRepository<SyncOperation, long> _results;
    private readonly IRepository<RegisteredDevice, long> _devices;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<Branch> _branches;

    public SyncConflictAppService(
        OfflineOperations operations,
        OfflineSync sync,
        BookingTransaction transaction,
        BookingManager bookings,
        MedicalVisitManager visitManager,
        MedicalVisitReader visits,
        DoctorAccess doctorAccess,
        SensitiveAccessRecorder recorder,
        ClinicPatients patients,
        MedicalAuthors names,
        IRepository<SyncConflict, long> conflicts,
        IRepository<SyncOperation, long> results,
        IRepository<RegisteredDevice, long> devices,
        IRepository<Appointment, long> appointments,
        IRepository<ScheduleSession> sessions,
        IRepository<Branch> branches)
    {
        _operations = operations;
        _sync = sync;
        _transaction = transaction;
        _bookings = bookings;
        _visitManager = visitManager;
        _visits = visits;
        _doctorAccess = doctorAccess;
        _recorder = recorder;
        _patients = patients;
        _names = names;
        _conflicts = conflicts;
        _results = results;
        _devices = devices;
        _appointments = appointments;
        _sessions = sessions;
        _branches = branches;
    }

    public async Task<PagedResultDto<SyncConflictDto>> GetAllAsync(GetSyncConflictsDto input)
    {
        await CheckAsync();
        var rows = Rows().Where(r => r.Conflict.Status == SyncConflictStatus.Open != input.IsClosed);
        var count = await rows.CountAsync();
        var page = await (input.IsClosed
                ? rows.OrderByDescending(r => r.Conflict.ResolvedAt).ThenByDescending(r => r.Conflict.Id)
                : rows.OrderBy(r => r.Operation.ExecutedAt).ThenBy(r => r.Conflict.Id))
            .PageBy(input).ToListAsync();
        var may = await GetRightsAsync();

        return new PagedResultDto<SyncConflictDto>(
            count, await FillAsync(page, page.ConvertAll(_ => new SyncConflictDto()), may));
    }

    public async Task<SyncConflictDetailsDto> GetAsync(EntityDto<long> input)
    {
        await CheckAsync();
        var row = await Rows().FirstOrDefaultAsync(r => r.Conflict.Id == input.Id)
            ?? throw new EntityNotFoundException(typeof(SyncConflict), input.Id);
        var may = await GetRightsAsync();
        var dto = (await FillAsync(new List<Row> { row }, new List<SyncConflictDetailsDto> { new() }, may)).Single();
        var appointment = row.Appointment;
        (dto.AppointmentStatus, dto.AppointmentDate) = (appointment?.Status, appointment?.LocalDate);
        dto.AppointmentTime = appointment?.StartTime;
        if (row.Conflict.PayloadJson == null || row.Conflict.IsMedical && !may.IsDoctor)
        {
            return dto;
        }

        var operation = OfflineOperations.Read(row.Conflict.PayloadJson);
        dto.CanAdmit = CanAdmit(row, operation) && may.Has(PermissionNames.Clinic_Appointments_Create);
        dto.Amount = may.Has(PermissionNames.Clinic_Payments_View) || may.Has(PermissionNames.Clinic_Payments_Verify)
            ? operation.Amount
            : null;
        dto.UrgentReason = operation.UrgentReason;
        dto.Booking = operation.Booking;
        if (dto.Booking != null && !may.Has(PermissionNames.Clinic_Patients_View))
        {
            dto.Booking.PhoneNumber = null;
        }

        if (row.Conflict.IsMedical)
        {
            dto.Visit = operation.Visit;
            if (appointment != null)
            {
                var branches = await _branches.GetAll()
                    .Where(b => b.Id == appointment.BranchId).ToDictionaryAsync(b => b.Id, b => b.Name);
                dto.ServerVisit = (await FindVisitAsync(appointment.Id))?.ToDto(branches);
                await _recorder.RecordAsync(nameof(MedicalRecord), appointment.TenantPatientId, SensitiveAccessLog.View);
            }
        }

        return dto;
    }

    /// <summary>
    /// Does it after all, at the time it was done, with the permission of the caller. What was waiting for a booking
    /// follows it.
    /// </summary>
    [UnitOfWork(IsDisabled = true)]
    public async Task<ConflictsAppliedDto> ApplyAsync(ApplySyncConflictDto input)
    {
        var (row, operation, user) = await _transaction.ReadAsync(() => GetOpenAsync(input.Id));
        if (!OfflineOperations.IsValid(operation))
        {
            throw new UserFriendlyException(L("SyncCannotApply"));
        }

        if (operation.Type == OfflineOperationType.SaveVisit)
        {
            await ApplyVisitAsync(row, operation, input);
            return new ConflictsAppliedDto { Applied = 1 };
        }

        if (operation.Type == OfflineOperationType.Book && input.Place != null)
        {
            var place = input.Place;
            (operation.Booking.ScheduleSessionId, operation.Booking.SessionDate) = (place.ScheduleSessionId, place.SessionDate);
            operation.Booking.StartUtc = place.StartUtc == null
                ? null : DateTime.SpecifyKind(place.StartUtc.Value.ToUniversalTime(), DateTimeKind.Utc);
        }

        if (operation.Type == OfflineOperationType.Book && !string.IsNullOrWhiteSpace(input.PhoneNumber))
        {
            operation.Booking.PhoneNumber = input.PhoneNumber;
        }

        var appointmentId = await RunAsync(row, operation, user);
        var rest = operation.Type == OfflineOperationType.Book
            ? await ApplyWaitingAsync(appointmentId)
            : new ConflictsAppliedDto();
        rest.Applied++;

        return rest;
    }

    /// <summary>
    /// The patient came, although the appointment was cancelled or moved: they get a new one without a time, in the session
    /// they came to. The old one stays as it is. Everything that was done for them offline follows.
    /// </summary>
    [UnitOfWork(IsDisabled = true)]
    public async Task<ConflictsAppliedDto> AdmitAsync(EntityDto<long> input)
    {
        var (row, operation, _) = await _transaction.ReadAsync(async () =>
        {
            await _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Appointments_Create);
            return await GetOpenAsync(input.Id);
        });
        if (!CanAdmit(row, operation))
        {
            throw new UserFriendlyException(L("SyncCannotAdmit"));
        }

        var oldId = row.Appointment.Id;
        long newId = 0;
        var branchId = await _transaction.ReadAsync(async () =>
            (await _sessions.GetAsync(operation.ScheduleSessionId.Value)).BranchId);
        await _transaction.ReplayAsync(
            new Replay(row.Operation.ExecutedAt, SaveResult: async number =>
            {
                newId = await _appointments.GetAll().Where(a => a.Number == (string)number).Select(a => a.Id).SingleAsync();
                var open = await _conflicts.GetAll()
                    .Where(c => c.AppointmentId == oldId && c.Status == SyncConflictStatus.Open).ToListAsync();
                if (open.All(c => c.Id != row.Conflict.Id))
                {
                    throw new UserFriendlyException(L("SyncConflictClosed"));
                }

                open.ForEach(c => c.AppointmentId = newId);
            }),
            () => _bookings.AdmitAsync(
                Guid.NewGuid(), oldId, branchId, operation.ScheduleSessionId.Value, operation.SessionDate.Value));

        return await ApplyWaitingAsync(newId);
    }

    public async Task DismissAsync(DismissSyncConflictDto input)
    {
        var (row, _, _) = await GetOpenAsync(input.Id);
        var conflict = await _conflicts.GetAsync(row.Conflict.Id);
        Close(conflict, SyncConflictStatus.Dismissed);
        conflict.Note = input.Note.Trim();
    }

    /// <summary>Applies what waits for an appointment, in order, until something is refused again.</summary>
    private async Task<ConflictsAppliedDto> ApplyWaitingAsync(long appointmentId)
    {
        var result = new ConflictsAppliedDto();
        var waiting = await _transaction.ReadAsync(() => Rows()
            .Where(r => r.Conflict.Status == SyncConflictStatus.Open && r.Conflict.AppointmentId == appointmentId)
            .OrderBy(r => r.Operation.ExecutedAt).ThenBy(r => r.Operation.Sequence).ThenBy(r => r.Conflict.Id)
            .ToListAsync());
        var may = await _transaction.ReadAsync(GetRightsAsync);
        foreach (var row in waiting)
        {
            var operation = OfflineOperations.Read(row.Conflict.PayloadJson);
            if (!may.May(row.Operation.Type) || !OfflineOperations.IsValid(operation))
            {
                continue; // For someone else
            }

            // The patient has a new appointment, in the session they came to
            var appointment = row.Appointment;
            (operation.ScheduleSessionId, operation.SessionDate) = (appointment.ScheduleSessionId, appointment.SessionDate);
            try
            {
                await RunAsync(row, operation, new OfflineUser(appointment.DoctorId, may.IsDoctor));
                result.Applied++;
            }
            catch (UserFriendlyException exception)
            {
                result.Message = exception.Message;
                break;
            }
        }

        return result;
    }

    /// <returns>The appointment it was about, or that it made.</returns>
    private async Task<long> RunAsync(Row row, OfflineOperationDto operation, OfflineUser user)
    {
        var appointmentId = await FindAppointmentAsync(row);
        if (appointmentId == null && operation.Type != OfflineOperationType.Book)
        {
            throw new UserFriendlyException(L("SyncBookingFirst"));
        }

        var result = 0L;
        await _operations.RunAsync(operation, appointmentId, user, row.Operation.ExecutedAt, false, async (id, _) =>
        {
            result = id;
            var conflict = await _conflicts.GetAsync(row.Conflict.Id);
            Close(conflict, SyncConflictStatus.Applied);
            conflict.AppointmentId = id;
            conflict.PayloadJson = null;
            if (operation.Type == OfflineOperationType.Book)
            {
                await _sync.LinkToBookingAsync(operation.Id, id);
            }
        });

        return result;
    }

    /// <summary>
    /// Both texts become versions of the visit, and the one that the doctor chose is the last. So nothing is lost, and
    /// nobody has to compare in a hurry.
    /// </summary>
    private async Task ApplyVisitAsync(Row row, OfflineOperationDto operation, ApplySyncConflictDto input)
    {
        var appointmentId = await FindAppointmentAsync(row) ?? throw new UserFriendlyException(L("SyncBookingFirst"));
        if (input.VisitChoice == VisitChoice.Merged && input.Visit == null)
        {
            throw new UserFriendlyException(L("MedicalVisitEmpty"));
        }

        await _operations.InTransactionAsync(async () =>
        {
            var server = await FindVisitAsync(appointmentId);
            if ((server?.Visit.VersionNumber ?? 0) != (input.Visit?.VersionNumber ?? 0))
            {
                throw new UserFriendlyException(L("MedicalChangedMeanwhile"));
            }

            if (server != null && input.VisitChoice == null)
            {
                throw new UserFriendlyException(L("SyncChooseNotes"));
            }

            var visit = await _visitManager.SaveAsync(
                appointmentId, server?.Visit.VersionNumber ?? 0, OfflineOperations.ToText(operation.Visit),
                isForHistory: input.VisitChoice == VisitChoice.Merged || input.VisitChoice == VisitChoice.Server && server != null);
            await CurrentUnitOfWork.SaveChangesAsync();
            if (input.VisitChoice == VisitChoice.Merged)
            {
                await _visitManager.SaveAsync(appointmentId, visit.VersionNumber, OfflineOperations.ToText(input.Visit));
            }
            else if (input.VisitChoice == VisitChoice.Server && server != null)
            {
                await _visitManager.RestoreAsync(appointmentId, visit.VersionNumber, server.Version);
            }

            await _recorder.RecordAsync(nameof(MedicalVisit), visit.Id, SensitiveAccessLog.Update);
            var conflict = await _conflicts.GetAsync(row.Conflict.Id);
            Close(conflict, SyncConflictStatus.Applied);
            conflict.AppointmentId = appointmentId;
            conflict.PayloadJson = null;
        });
    }

    /// <summary>The booking it belongs to may have arrived at the same moment, when neither knew of the other.</summary>
    private async Task<long?> FindAppointmentAsync(Row row)
    {
        var bookingId = row.Conflict.BookingOperationId;

        return row.Conflict.AppointmentId ??
               (bookingId == null ? null : await _transaction.ReadAsync(() => _sync.FindBookedAsync(bookingId.Value)));
    }

    private Task<MedicalVisitRow> FindVisitAsync(long appointmentId)
    {
        return _visits.GetCurrent().FirstOrDefaultAsync(v => v.Appointment.Id == appointmentId);
    }

    private void Close(SyncConflict conflict, SyncConflictStatus status)
    {
        if (conflict.Status != SyncConflictStatus.Open)
        {
            throw new UserFriendlyException(L("SyncConflictClosed"));
        }

        (conflict.Status, conflict.ResolvedAt, conflict.ResolvedByUserId) = (status, Clock.Now, AbpSession.GetUserId());
    }

    private async Task<(Row Row, OfflineOperationDto Operation, OfflineUser User)> GetOpenAsync(long id)
    {
        await CheckAsync();
        var row = await Rows().FirstOrDefaultAsync(r => r.Conflict.Id == id)
            ?? throw new EntityNotFoundException(typeof(SyncConflict), id);
        var may = await GetRightsAsync();
        if (!may.May(row.Operation.Type))
        {
            throw new AbpAuthorizationException(L("SyncNotYours"));
        }

        var doctorId = await _doctorAccess.CheckForWorkAsync(OfflineOperations.GetPermission(row.Operation.Type));
        if (row.Conflict.Status != SyncConflictStatus.Open)
        {
            throw new UserFriendlyException(L("SyncConflictClosed"));
        }

        return (row, OfflineOperations.Read(row.Conflict.PayloadJson), new OfflineUser(doctorId, may.IsDoctor));
    }

    /// <summary>
    /// They came to a session of that day, and their appointment is not there any more. One that is only over, or still
    /// there, was refused for another reason.
    /// </summary>
    private static bool CanAdmit(Row row, OfflineOperationDto operation)
    {
        return row.Conflict.Status == SyncConflictStatus.Open && row.Appointment != null &&
               operation.Type is OfflineOperationType.CheckIn or OfflineOperationType.Start &&
               operation.ScheduleSessionId != null && operation.SessionDate != null &&
               (row.Appointment.Status is AppointmentStatus.CancelledByDoctor or AppointmentStatus.CancelledByPatient
                    or AppointmentStatus.ReschedulingPending ||
                row.Appointment.ScheduleSessionId != operation.ScheduleSessionId ||
                row.Appointment.SessionDate != operation.SessionDate);
    }

    private Task<int> CheckAsync()
    {
        return _doctorAccess.CheckAsync(PermissionNames.Clinic_Queue, PermissionNames.Clinic_Appointments_View);
    }

    private async Task<Rights> GetRightsAsync()
    {
        var granted = new HashSet<string>();
        foreach (var permission in new[]
                 {
                     PermissionNames.Clinic_Queue, PermissionNames.Clinic_Appointments_Create,
                     PermissionNames.Clinic_Payments_Verify, PermissionNames.Clinic_Payments_View,
                     PermissionNames.Clinic_Patients_View,
                     PermissionNames.Clinic_Medical_Edit
                 })
        {
            if (await IsGrantedAsync(permission))
            {
                granted.Add(permission);
            }
        }

        return new Rights(granted);
    }

    private IQueryable<Row> Rows()
    {
        return from conflict in _conflicts.GetAll().AsNoTracking()
            join operation in _results.GetAll().AsNoTracking() on conflict.SyncOperationId equals operation.Id
            join device in _devices.GetAll().AsNoTracking() on operation.DeviceId equals device.Id
            join appointment in _appointments.GetAll().AsNoTracking()
                on conflict.AppointmentId equals appointment.Id into appointments
            from appointment in appointments.DefaultIfEmpty()
            select new Row { Conflict = conflict, Operation = operation, DeviceName = device.Name, Appointment = appointment };
    }

    private async Task<List<T>> FillAsync<T>(List<Row> rows, List<T> dtos, Rights may)
        where T : SyncConflictDto
    {
        var names = await _names.GetNamesAsync(
            rows.Select(r => (long?)r.Operation.UserId).Concat(rows.Select(r => r.Conflict.ResolvedByUserId)));
        var patientIds = rows.Where(r => r.Appointment != null).Select(r => r.Appointment.TenantPatientId).ToList();
        var patients = await (await _patients.GetAllAsync())
            .Where(p => patientIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.FullName);
        for (var i = 0; i < rows.Count; i++)
        {
            var (dto, row) = (dtos[i], rows[i]);
            var (conflict, operation) = (row.Conflict, row.Operation);
            dto.Id = conflict.Id;
            dto.Type = operation.Type;
            dto.Result = operation.Result;
            dto.Reason = operation.Reason;
            dto.Message = conflict.Message;
            dto.ExecutedAt = operation.ExecutedAt;
            dto.UserName = names.GetValueOrDefault(operation.UserId);
            dto.DeviceName = row.DeviceName;
            dto.AppointmentId = conflict.AppointmentId;
            dto.AppointmentNumber = row.Appointment?.Number;
            dto.PatientName = row.Appointment != null
                ? patients.GetValueOrDefault(row.Appointment.TenantPatientId)
                : conflict.PayloadJson == null ? null : OfflineOperations.Read(conflict.PayloadJson).Booking?.FullName;
            dto.Status = conflict.Status;
            dto.ResolvedAt = conflict.ResolvedAt;
            dto.ResolvedBy = names.GetValueOrDefault(conflict.ResolvedByUserId ?? 0);
            dto.Note = conflict.IsMedical && !may.IsDoctor ? null : conflict.Note;
            dto.CanResolve = conflict.Status == SyncConflictStatus.Open && may.May(operation.Type);
        }

        return dtos;
    }

    private class Row
    {
        public SyncConflict Conflict { get; set; }

        public SyncOperation Operation { get; set; }

        public string DeviceName { get; set; }

        /// <summary>Null for a booking that was never made.</summary>
        public Appointment Appointment { get; set; }
    }

    private record Rights(IReadOnlySet<string> Granted)
    {
        public bool IsDoctor => Has(PermissionNames.Clinic_Medical_Edit);

        public bool Has(string permission) => Granted.Contains(permission);

        public bool May(OfflineOperationType type)
        {
            return Has(OfflineOperations.GetPermission(type)) && (IsDoctor || !OfflineOperations.IsForDoctor(type));
        }
    }
}
