using Abp.Authorization;
using Abp.Dependency;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Doctors;
using Nabda.Medical;
using Nabda.Offline.Dto;
using Nabda.Timing;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Nabda.Offline;

/// <summary>
/// Takes what a device did offline, one operation at a time. Each gets one answer, saved with what it changed: if the
/// connection breaks, the device sends the same again and gets the same answer.
/// </summary>
public class OfflineSync : DomainService, ITransientDependency
{
    /// <summary>Longer than anything within the limits of <see cref="OfflineOperationDto"/>.</summary>
    private const int MaxLength = 100_000;

    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    private readonly OfflineOperations _operations;
    private readonly BookingTransaction _transaction;
    private readonly DoctorAccess _doctorAccess;
    private readonly IPermissionChecker _permissions;
    private readonly IDatabaseErrors _errors;
    private readonly IRepository<SyncOperation, long> _results;
    private readonly IRepository<SyncConflict, long> _conflicts;
    private readonly IRepository<Appointment, long> _appointments;

    public OfflineSync(
        OfflineOperations operations,
        BookingTransaction transaction,
        DoctorAccess doctorAccess,
        IPermissionChecker permissions,
        IDatabaseErrors errors,
        IRepository<SyncOperation, long> results,
        IRepository<SyncConflict, long> conflicts,
        IRepository<Appointment, long> appointments)
    {
        _operations = operations;
        _transaction = transaction;
        _doctorAccess = doctorAccess;
        _permissions = permissions;
        _errors = errors;
        _results = results;
        _conflicts = conflicts;
        _appointments = appointments;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <returns>Without a result if the same operation should be sent again later.</returns>
    public async Task<OperationResultDto> TakeAsync(RegisteredDevice device, long userId, string json)
    {
        var operation = json?.Length <= MaxLength ? OfflineOperations.Read(json) : null;
        if (operation == null || operation.Id == Guid.Empty)
        {
            // Nothing to save it under. The device keeps it and shows it
            return new OperationResultDto { Id = operation?.Id ?? Guid.Empty, Result = SyncResult.Rejected, Reason = SyncReason.Invalid };
        }

        var row = new Row(
            device, userId, operation, GetTime(operation.ExecutedAt), SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        try
        {
            return await FindResultAsync(row) ?? await RunAsync(row);
        }
        catch (Exception exception) when (_errors.IsDuplicate(exception, OfflineIndexes.Operation))
        {
            return await FindResultAsync(row); // Sent twice at the same moment
        }
        catch (Exception exception) when (IsTemporary(exception))
        {
            Logger.Warn($"Operation {operation.Id} of device {device.Id} has to be sent again.", exception);
            return new OperationResultDto { Id = operation.Id };
        }
    }

    private async Task<OperationResultDto> RunAsync(Row row)
    {
        var operation = row.Operation;
        try
        {
            var (reason, result, appointmentId, user) = await CheckAsync(row);
            if (reason != SyncReason.None)
            {
                return await RefuseAsync(row, result, reason, appointmentId);
            }

            var saved = new OperationResultDto { Id = operation.Id, Result = SyncResult.Applied };
            await _operations.RunAsync(operation, appointmentId, user, row.At, true, async (id, how) =>
            {
                (saved.AppointmentId, saved.Reason) = (id, how);
                await AddAsync(row, SyncResult.Applied, how, id);
                if (operation.Type == OfflineOperationType.Book)
                {
                    await LinkToBookingAsync(operation.Id, id);
                }
            });

            return saved;
        }
        catch (EntityNotFoundException)
        {
            return await RefuseAsync(row, SyncResult.Rejected, SyncReason.NotFound, null);
        }
        catch (ChangedMeanwhileException)
        {
            return await RefuseAsync(
                row, SyncResult.Conflict, SyncReason.Superseded, await FindAppointmentAsync(operation));
        }
        catch (UserFriendlyException exception) when (!IsTemporary(exception))
        {
            return await RefuseAsync(
                row, SyncResult.Conflict, SyncReason.Refused, await FindAppointmentAsync(operation), exception.Message);
        }
        catch (Exception exception) when (
            !IsTemporary(exception) && !_errors.IsDuplicate(exception, OfflineIndexes.Operation))
        {
            // Sent again it would fail again, and hold up everything after it
            Logger.Error($"Operation {operation.Id} of device {row.Device.Id} failed.", exception);
            return await RefuseAsync(row, SyncResult.Rejected, SyncReason.Failed, await FindAppointmentAsync(operation));
        }
    }

    private Task<(SyncReason Reason, SyncResult Result, long? AppointmentId, OfflineUser User)> CheckAsync(Row row)
    {
        return _transaction.ReadAsync(async () =>
        {
            var (operation, device) = (row.Operation, row.Device);
            if (!OfflineOperations.IsValid(operation) ||
                operation.QueueNumber != null && operation.QueueNumber / 1000 != device.Code)
            {
                return Refused(SyncReason.Invalid);
            }

            long? appointmentId = operation.AppointmentId;
            if (operation.BookingOperationId != null)
            {
                appointmentId = await FindBookedAsync(operation.BookingOperationId.Value);
                if (appointmentId == null)
                {
                    return (SyncReason.DependsOnConflict, SyncResult.Conflict, null, null);
                }
            }

            appointmentId = await FindAdmittedAsync(appointmentId, row.At) ?? appointmentId;
            var appointment = appointmentId == null
                ? null
                : await (await _appointments.GetAllAsync()).AsNoTracking().FirstOrDefaultAsync(a => a.Id == appointmentId);
            if (appointment == null && operation.Type != OfflineOperationType.Book)
            {
                return Refused(SyncReason.NotFound);
            }

            // Whoever read a record has read it, whatever they or the device may do by now
            if (operation.Type == OfflineOperationType.RecordViewed)
            {
                return (SyncReason.None, default, appointmentId, null);
            }

            if (device.Status != DeviceStatus.Approved)
            {
                return Refused(SyncReason.DeviceRevoked, appointmentId);
            }

            if (row.At < device.ApprovedAt || row.At < Clock.Now - MaxAge)
            {
                return Refused(SyncReason.TooOld, appointmentId);
            }

            var branchId = operation.Booking?.BranchId ?? appointment.BranchId;
            if (device.BranchId != null && device.BranchId != branchId ||
                operation.Type == OfflineOperationType.Book && !device.CanBook)
            {
                return Refused(SyncReason.DeviceNotAllowed, appointmentId);
            }

            var isDoctor = await _permissions.IsGrantedAsync(PermissionNames.Clinic_Medical_Edit);
            var permission = OfflineOperations.GetPermission(operation.Type);
            if (!await _permissions.IsGrantedAsync(permission) || OfflineOperations.IsForDoctor(operation.Type) && !isDoctor)
            {
                return Refused(SyncReason.PermissionMissing, appointmentId);
            }

            if (operation.Type == OfflineOperationType.SaveVisit && await CountsOnRefusedNotesAsync(row, appointmentId.Value))
            {
                // Its version number counts on notes that are not there
                return (SyncReason.DependsOnConflict, SyncResult.Conflict, appointmentId, null);
            }

            return (SyncReason.None, default, appointmentId,
                new OfflineUser(await _doctorAccess.CheckForWorkAsync(permission), isDoctor));
        });

        static (SyncReason, SyncResult, long?, OfflineUser) Refused(SyncReason reason, long? appointmentId = null)
        {
            return (reason, SyncResult.Rejected, appointmentId, null);
        }
    }

    /// <summary>The appointment that an offline booking became, if it did.</summary>
    public async Task<long?> FindBookedAsync(Guid bookingOperationId)
    {
        return await (
                from operation in await _results.GetAllAsync()
                where operation.ClientOperationId == bookingOperationId && operation.Type == OfflineOperationType.Book
                join conflict in await _conflicts.GetAllAsync() on operation.Id equals conflict.SyncOperationId into conflicts
                from conflict in conflicts.DefaultIfEmpty()
                select conflict == null ? operation.AppointmentId : conflict.AppointmentId)
            .FirstOrDefaultAsync();
    }

    /// <summary>What was done for an offline booking and came before it, from another user of the device.</summary>
    public async Task LinkToBookingAsync(Guid bookingOperationId, long appointmentId)
    {
        var waiting = await (await _conflicts.GetAllAsync())
            .Where(c => c.BookingOperationId == bookingOperationId && c.Status == SyncConflictStatus.Open).ToListAsync();
        waiting.ForEach(c => c.AppointmentId = appointmentId);
    }

    /// <summary>
    /// The new appointment of a patient who came for one that was cancelled or moved, if they were admitted already. Only
    /// for what was done on that day: the old one may have been moved to a day that is still to come.
    /// </summary>
    private async Task<long?> FindAdmittedAsync(long? appointmentId, DateTime at)
    {
        if (appointmentId == null)
        {
            return null;
        }

        var today = EgyptTime.Today(at);
        var yesterday = today.AddDays(-1); // A session can go on after midnight

        return await (
                from operation in await _results.GetAllAsync()
                where operation.AppointmentId == appointmentId
                join conflict in await _conflicts.GetAllAsync() on operation.Id equals conflict.SyncOperationId
                where conflict.AppointmentId != null && conflict.AppointmentId != appointmentId
                join admitted in await _appointments.GetAllAsync() on conflict.AppointmentId equals admitted.Id
                where admitted.SessionDate == today || admitted.SessionDate == yesterday
                orderby admitted.Id descending
                select (long?)admitted.Id)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// The doctor wrote them on top of notes that are not on the server: nobody has decided about those yet, or they were
    /// dismissed after these had been written.
    /// </summary>
    private async Task<bool> CountsOnRefusedNotesAsync(Row row, long appointmentId)
    {
        var (deviceId, at) = (row.Device.Id, row.At);

        return await (
                from conflict in await _conflicts.GetAllAsync()
                where conflict.AppointmentId == appointmentId && conflict.IsMedical
                join operation in await _results.GetAllAsync() on conflict.SyncOperationId equals operation.Id
                where conflict.Status == SyncConflictStatus.Open ||
                      conflict.Status == SyncConflictStatus.Dismissed && operation.DeviceId == deviceId &&
                      operation.ExecutedAt <= at && conflict.ResolvedAt > at
                select conflict.Id)
            .AnyAsync();
    }

    /// <summary>An operation about an appointment that is not this clinic's keeps no link to it.</summary>
    private Task<long?> FindAppointmentAsync(OfflineOperationDto operation)
    {
        return _transaction.ReadAsync(async () =>
        {
            var id = operation.BookingOperationId == null
                ? await FindAdmittedAsync(operation.AppointmentId, GetTime(operation.ExecutedAt)) ?? operation.AppointmentId
                : await FindBookedAsync(operation.BookingOperationId.Value);

            return id != null && await _appointments.CountAsync(a => a.Id == id) > 0 ? id : null;
        });
    }

    private async Task<OperationResultDto> FindResultAsync(Row row)
    {
        var id = row.Operation.Id;
        var found = await _transaction.ReadAsync(async () => await (
                from operation in await _results.GetAllAsync()
                where operation.ClientOperationId == id
                join conflict in await _conflicts.GetAllAsync() on operation.Id equals conflict.SyncOperationId into conflicts
                from conflict in conflicts.DefaultIfEmpty()
                select new { Operation = operation, conflict.Message })
            .AsNoTracking().FirstOrDefaultAsync());
        if (found == null)
        {
            return null;
        }

        var saved = found.Operation;
        if (saved.DeviceId != row.Device.Id || saved.UserId != row.UserId || !saved.PayloadHash.AsSpan().SequenceEqual(row.Hash))
        {
            return new OperationResultDto { Id = id, Result = SyncResult.Rejected, Reason = SyncReason.Invalid };
        }

        return new OperationResultDto
        {
            Id = id, Result = saved.Result, Reason = saved.Reason, Message = found.Message, AppointmentId = saved.AppointmentId
        };
    }

    private async Task<OperationResultDto> RefuseAsync(
        Row row, SyncResult result, SyncReason reason, long? appointmentId, string message = null)
    {
        message = message?.Length > SyncConflict.MaxMessageLength ? message[..SyncConflict.MaxMessageLength] : message;
        await _operations.InTransactionAsync(async () =>
        {
            var saved = await AddAsync(row, result, reason, appointmentId);
            await CurrentUnitOfWork.SaveChangesAsync();
            await _conflicts.InsertAsync(new SyncConflict
            {
                TenantId = saved.TenantId,
                SyncOperationId = saved.Id,
                IsMedical = row.Operation.Type == OfflineOperationType.SaveVisit,
                Message = message,
                AppointmentId = appointmentId,
                BookingOperationId = row.Operation.BookingOperationId,
                PayloadJson = OfflineOperations.Write(row.Operation)
            });
        });

        return new OperationResultDto
        {
            Id = row.Operation.Id, Result = result, Reason = reason, Message = message, AppointmentId = appointmentId
        };
    }

    private Task<SyncOperation> AddAsync(Row row, SyncResult result, SyncReason reason, long? appointmentId)
    {
        return _results.InsertAsync(new SyncOperation
        {
            TenantId = row.Device.TenantId,
            DeviceId = row.Device.Id,
            UserId = row.UserId,
            ClientOperationId = row.Operation.Id,
            Sequence = row.Operation.Sequence,
            Type = row.Operation.Type,
            ExecutedAt = row.At,
            PayloadHash = row.Hash,
            Result = result,
            Reason = reason,
            AppointmentId = appointmentId
        });
    }

    private bool IsTemporary(Exception exception)
    {
        return exception is BookingRefusedException { Refusal: BookingRefusal.TryAgain } || _errors.IsTemporary(exception);
    }

    /// <summary>A device cannot have done something later than now.</summary>
    private static DateTime GetTime(DateTime time)
    {
        var utc = time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : time.ToUniversalTime();
        var now = Clock.Now;

        return utc < now ? utc : now;
    }

    private record Row(RegisteredDevice Device, long UserId, OfflineOperationDto Operation, DateTime At, byte[] Hash);
}
