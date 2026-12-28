using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Patients;
using Nabda.Queue.Dto;
using Nabda.Scheduling;
using Nabda.Timing;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Queue;

/// <summary>
/// For the reception and the doctor on the day itself. What changes the queue has no unit of work:
/// <see cref="QueueManager"/> opens its own.
/// </summary>
[AbpAuthorize(PermissionNames.Clinic_Queue)]
public class QueueAppService : NabdaAppServiceBase, IQueueAppService
{
    private readonly QueueManager _queue;
    private readonly BookingTransaction _transaction;
    private readonly DoctorAccess _doctorAccess;
    private readonly ClinicPatients _patients;
    private readonly IRepository<QueueEntry, long> _entries;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<DoctorSettings> _settings;

    public QueueAppService(
        QueueManager queue,
        BookingTransaction transaction,
        DoctorAccess doctorAccess,
        ClinicPatients patients,
        IRepository<QueueEntry, long> entries,
        IRepository<Appointment, long> appointments,
        IRepository<ScheduleSession> sessions,
        IRepository<Branch> branches,
        IRepository<DoctorSettings> settings)
    {
        _queue = queue;
        _transaction = transaction;
        _doctorAccess = doctorAccess;
        _patients = patients;
        _entries = entries;
        _appointments = appointments;
        _sessions = sessions;
        _branches = branches;
        _settings = settings;
    }

    public async Task<DailyQueueDto> GetAsync(GetDailyQueueDto input)
    {
        var doctorId = await _doctorAccess.CheckAsync(PermissionNames.Clinic_Queue);
        var now = Clock.Now;
        var date = input.Date ?? EgyptTime.Today(now);
        var patients = await _patients.GetAllAsync();
        var appointments = await (
                from appointment in _appointments.GetAll().AsNoTracking()
                where appointment.SessionDate == date
                join patient in patients on appointment.TenantPatientId equals patient.Id
                select new { appointment, patient.FullName })
            .ToListAsync();
        var entries = await _entries.GetAll().AsNoTracking()
            .Where(e => e.QueueDate == date).ToDictionaryAsync(e => e.AppointmentId);
        var sessions = (await _sessions.GetAll().AsNoTracking()
                .Where(s => s.OwnerDoctorId == doctorId &&
                            (input.BranchId == null || s.BranchId == input.BranchId))
                .ToListAsync())
            // Its days may have changed since the appointments were made
            .Where(s => s.OccursOn(date) || appointments.Any(a => a.appointment.ScheduleSessionId == s.Id))
            .OrderBy(s => s.StartTime).ThenBy(s => s.Id);
        var branches = await _branches.GetAll()
            .Where(b => b.OwnerDoctorId == doctorId).ToDictionaryAsync(b => b.Id, b => b.Name);
        var lateAfterMinutes = (await _settings.FirstOrDefaultAsync(s => true) ?? new DoctorSettings()).LateAfterMinutes;

        return new DailyQueueDto
        {
            Date = date,
            OpenConsultation = await _entries.GetAll()
                .Where(e => e.Status == QueueStatus.InConsultation)
                .Select(e => new OpenConsultationDto
                {
                    Id = e.Id, Date = e.QueueDate, ScheduleSessionId = e.ScheduleSessionId, QueueNumber = e.QueueNumber
                })
                .FirstOrDefaultAsync(),
            Sessions = sessions.Select(s => new QueueSessionDto
            {
                ScheduleSessionId = s.Id,
                BranchId = s.BranchId,
                BranchName = branches.GetValueOrDefault(s.BranchId),
                StartTime = s.StartTime,
                EndTime = s.EndTime,
                Patients = GetPatients(s.Id)
            }).ToList()
        };

        List<QueueItemDto> GetPatients(int sessionId)
        {
            var rows = appointments.Where(a => a.appointment.ScheduleSessionId == sessionId).ToList();
            var places = QueueOrder.GetWaiting(
                    rows.Where(r => entries.ContainsKey(r.appointment.Id))
                        .Select(r => new QueuedPatient(
                            entries[r.appointment.Id], r.appointment.Source == AppointmentSource.WalkIn, r.appointment.StartUtc))
                        .ToList(),
                    lateAfterMinutes, now)
                .Select((p, index) => (p.Entry.AppointmentId, index))
                .ToDictionary(p => p.AppointmentId, p => p.index);

            return rows
                .Select(r => ToDto(r.appointment, r.FullName, entries.GetValueOrDefault(r.appointment.Id)))
                // Someone who cancelled before the day is not part of it
                .Where(i => i.Status != null || i.AppointmentStatus is AppointmentStatus.Pending or AppointmentStatus.Confirmed
                    or AppointmentStatus.NoShow)
                .OrderBy(GetGroup)
                .ThenBy(i => places.GetValueOrDefault(i.AppointmentId))
                .ThenBy(i => i.StartTime)
                .ThenBy(i => i.AppointmentId)
                .ToList();
        }
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task<EntityDto<long>> CheckInAsync(EntityDto<long> input)
    {
        return new EntityDto<long>(await _queue.CheckInAsync(await GetDoctorIdAsync(), input.Id));
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task<CallResultDto> CallNextAsync(QueueSessionInput input)
    {
        return new CallResultDto
        {
            EntryId = await _queue.CallNextAsync(await GetDoctorIdAsync(), input.ScheduleSessionId, input.Date.Value)
        };
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task StartAsync(EntityDto<long> input)
    {
        await _queue.StartAsync(await GetDoctorIdAsync(), input.Id);
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task FinishAsync(EntityDto<long> input)
    {
        await _queue.FinishAsync(await GetDoctorIdAsync(), input.Id);
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task SkipAsync(EntityDto<long> input)
    {
        await _queue.SkipAsync(await GetDoctorIdAsync(), input.Id);
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task LeaveAsync(EntityDto<long> input)
    {
        await _queue.LeaveAsync(await GetDoctorIdAsync(), input.Id);
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task ReturnToWaitingAsync(EntityDto<long> input)
    {
        await _queue.ReturnToWaitingAsync(await GetDoctorIdAsync(), input.Id);
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task MarkUrgentAsync(MarkUrgentDto input)
    {
        await _queue.SetUrgentAsync(await GetDoctorIdAsync(), input.Id, input.Reason);
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task UnmarkUrgentAsync(EntityDto<long> input)
    {
        await _queue.SetUrgentAsync(await GetDoctorIdAsync(), input.Id, null);
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task<CloseSessionResultDto> CloseSessionAsync(QueueSessionInput input)
    {
        var closed = await _queue.CloseSessionAsync(
            await GetDoctorIdAsync(), input.ScheduleSessionId, input.Date.Value);

        return new CloseSessionResultDto { Missed = closed.Missed, Left = closed.Left, Unanswered = closed.Unanswered };
    }

    private Task<int> GetDoctorIdAsync()
    {
        return _transaction.ReadAsync(() => _doctorAccess.CheckAsync(PermissionNames.Clinic_Queue));
    }

    private static int GetGroup(QueueItemDto item)
    {
        return item.Status switch
        {
            QueueStatus.InConsultation => 0,
            QueueStatus.Called => 1,
            QueueStatus.Waiting or QueueStatus.Skipped => 2,
            null when item.AppointmentStatus != AppointmentStatus.NoShow => 3,
            _ => 4
        };
    }

    private static QueueItemDto ToDto(Appointment appointment, string patientName, QueueEntry entry)
    {
        return new QueueItemDto
        {
            AppointmentId = appointment.Id,
            AppointmentNumber = appointment.Number,
            AppointmentStatus = appointment.Status,
            Source = appointment.Source,
            PatientName = patientName,
            ServiceName = appointment.ServiceName,
            StartTime = appointment.StartTime,
            EntryId = entry?.Id,
            QueueNumber = entry?.QueueNumber,
            Status = entry?.Status,
            CheckInTime = entry?.CheckInTime,
            CalledTime = entry?.CalledTime,
            VisitStartTime = entry?.StartTime,
            VisitEndTime = entry?.EndTime,
            IsUrgent = entry?.IsUrgent == true,
            UrgentReason = entry?.UrgentReason,
            SkipCount = entry?.SkipCount ?? 0
        };
    }
}
