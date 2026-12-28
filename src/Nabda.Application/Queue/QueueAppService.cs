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
using System;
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
        var firstDate = input.Date ?? date.AddDays(-1);
        var patients = await _patients.GetAllAsync();
        var appointments = await (
                from appointment in _appointments.GetAll().AsNoTracking()
                where appointment.SessionDate >= firstDate && appointment.SessionDate <= date
                join patient in patients on appointment.TenantPatientId equals patient.Id
                select new { appointment, patient.FullName })
            .ToListAsync();
        var entries = await _entries.GetAll().AsNoTracking()
            .Where(e => e.QueueDate >= firstDate && e.QueueDate <= date).ToDictionaryAsync(e => e.AppointmentId);
        var sessions = (await _sessions.GetAll().AsNoTracking()
                .Where(s => s.OwnerDoctorId == doctorId &&
                            (input.BranchId == null || s.BranchId == input.BranchId))
                .ToListAsync())
            .SelectMany(s => new[] { firstDate, date }.Distinct().Select(d => (Session: s, Date: d)))
            .Where(s => IsShown(s.Session, s.Date))
            .OrderBy(s => s.Date).ThenBy(s => s.Session.StartTime).ThenBy(s => s.Session.Id);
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
                    Id = e.Id,
                    Date = e.QueueDate,
                    ScheduleSessionId = e.ScheduleSessionId,
                    QueueNumber = e.DisplayNumber
                })
                .FirstOrDefaultAsync(),
            Sessions = sessions.Select(s => new QueueSessionDto
            {
                ScheduleSessionId = s.Session.Id,
                Date = s.Date,
                BranchId = s.Session.BranchId,
                BranchName = branches.GetValueOrDefault(s.Session.BranchId),
                StartTime = s.Session.StartTime,
                EndTime = s.Session.EndTime,
                Patients = GetPatients(s.Session.Id, s.Date)
            }).ToList()
        };

        bool IsShown(ScheduleSession session, DateOnly day)
        {
            if (input.Date == null && day != date)
            {
                return session.OccursOn(day) && QueueManager.IsToday(session, day, now) ||
                       entries.Values.Any(e => e.IsPresent && e.IsFor(session.Id, day));
            }

            // Its days may have changed since the appointments were made
            return session.OccursOn(day) ||
                   appointments.Any(a => a.appointment.ScheduleSessionId == session.Id && a.appointment.SessionDate == day);
        }

        // Someone who left may have an appointment in another session by now
        QueueEntry FindEntry(Appointment appointment)
        {
            var entry = entries.GetValueOrDefault(appointment.Id);
            return entry?.IsFor(appointment.ScheduleSessionId, appointment.SessionDate) == true ? entry : null;
        }

        List<QueueItemDto> GetPatients(int sessionId, DateOnly day)
        {
            var rows = appointments
                .Where(a => a.appointment.ScheduleSessionId == sessionId && a.appointment.SessionDate == day).ToList();
            var places = QueueOrder.GetWaiting(
                    rows.Where(r => FindEntry(r.appointment) != null)
                        .Select(r => new QueuedPatient(FindEntry(r.appointment), r.appointment))
                        .ToList(),
                    lateAfterMinutes, now)
                .Select((p, index) => (p.Entry.AppointmentId, index))
                .ToDictionary(p => p.AppointmentId, p => p.index);

            return rows
                .Select(r => ToDto(r.appointment, r.FullName, FindEntry(r.appointment)))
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
        return _transaction.ReadAsync(() => _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Queue));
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
        var dto = new QueueItemDto();
        Fill(dto, appointment, patientName, entry);

        return dto;
    }

    /// <param name="entry">Null if the patient has not come.</param>
    internal static void Fill(QueueItemDto dto, Appointment appointment, string patientName, QueueEntry entry)
    {
        dto.AppointmentId = appointment.Id;
        dto.AppointmentNumber = appointment.Number;
        dto.AppointmentStatus = appointment.Status;
        dto.Source = appointment.Source;
        dto.Type = appointment.Type;
        dto.PatientName = patientName;
        dto.ServiceName = appointment.ServiceName;
        dto.StartTime = appointment.StartTime;
        dto.EntryId = entry?.Id;
        dto.QueueNumber = entry?.DisplayNumber;
        dto.Status = entry?.Status;
        dto.CheckInTime = entry?.CheckInTime;
        dto.CalledTime = entry?.CalledTime;
        dto.VisitStartTime = entry?.StartTime;
        dto.VisitEndTime = entry?.Status == QueueStatus.Completed ? entry.EndTime : null;
        dto.IsUrgent = entry?.IsUrgent == true;
        dto.UrgentReason = entry?.UrgentReason;
        dto.SkipCount = entry?.SkipCount ?? 0;
    }
}
