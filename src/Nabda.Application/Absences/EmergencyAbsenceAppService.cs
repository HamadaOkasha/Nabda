using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Linq.Extensions;
using Microsoft.EntityFrameworkCore;
using Nabda.Absences.Dto;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Dto;
using Nabda.Medical;
using Nabda.Patients;
using Nabda.Scheduling;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Absences;

/// <summary>
/// The doctor cannot be there. What became of each appointment is here. The reception works with
/// <see cref="AppointmentAppService.GetWithoutDoctorAsync"/>, which does not tell the reason.
/// </summary>
[AbpAuthorize(PermissionNames.Clinic_Schedule)]
public class EmergencyAbsenceAppService : NabdaAppServiceBase, IEmergencyAbsenceAppService
{
    private readonly EmergencyAbsenceManager _manager;
    private readonly BookingTransaction _transaction;
    private readonly DoctorAccess _doctorAccess;
    private readonly IRepository<EmergencyClosureEvent> _events;
    private readonly IRepository<EmergencyClosureTarget> _targets;
    private readonly IRepository<EmergencyClosureAppointment, long> _rows;
    private readonly IRepository<EmergencyRescheduleOffer, long> _offers;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<TenantPatient, long> _patients;
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly MedicalAuthors _userNames;

    public EmergencyAbsenceAppService(
        EmergencyAbsenceManager manager,
        BookingTransaction transaction,
        DoctorAccess doctorAccess,
        IRepository<EmergencyClosureEvent> events,
        IRepository<EmergencyClosureTarget> targets,
        IRepository<EmergencyClosureAppointment, long> rows,
        IRepository<EmergencyRescheduleOffer, long> offers,
        IRepository<Appointment, long> appointments,
        IRepository<TenantPatient, long> patients,
        IRepository<Branch> branches,
        IRepository<ScheduleSession> sessions,
        MedicalAuthors userNames)
    {
        _manager = manager;
        _transaction = transaction;
        _doctorAccess = doctorAccess;
        _events = events;
        _targets = targets;
        _rows = rows;
        _offers = offers;
        _appointments = appointments;
        _patients = patients;
        _branches = branches;
        _sessions = sessions;
        _userNames = userNames;
    }

    public async Task<PagedResultDto<EmergencyAbsenceDto>> GetAllAsync(PagedRequestDto input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Schedule);
        var rows = await _rows.GetAllAsync();
        var items = await _events.GetAll().OrderByDescending(e => e.StartUtc).ThenByDescending(e => e.Id).PageBy(input)
            .Select(e => new EmergencyAbsenceDto
            {
                Id = e.Id,
                StartUtc = e.StartUtc,
                EndUtc = e.EndUtc,
                OriginalEndUtc = e.OriginalEndUtc,
                IsCancelled = e.IsCancelled,
                AppointmentCount = rows.Count(r => r.EventId == e.Id),
                OpenCount = rows.Count(r => r.EventId == e.Id && r.Outcome == null)
            })
            .ToListAsync();

        return new PagedResultDto<EmergencyAbsenceDto>(await _events.CountAsync(), items);
    }

    public async Task<EmergencyAbsenceDetailsDto> GetAsync(EntityDto input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Schedule);
        var absence = await _events.GetAsync(input.Id);
        var rows = await _rows.GetAll().AsNoTracking()
            .Where(r => r.EventId == input.Id).OrderBy(r => r.OldDate).ThenBy(r => r.OldStartTime).ThenBy(r => r.Id)
            .ToListAsync();
        var names = await _userNames.GetNamesAsync(rows.SelectMany(r => new[] { r.ContactedByUserId, r.DecidedByUserId })
            .Append(absence.CreatorUserId).Append(absence.ChangedByUserId));
        // Also what was deleted since
        using (CurrentUnitOfWork.DisableFilter(AbpDataFilters.SoftDelete))
        {
            var branches = await _branches.GetAll().ToDictionaryAsync(b => b.Id, b => b.Name);
            var targets = await _targets.GetAll().Where(t => t.EventId == input.Id).ToListAsync();
            var sessionIds = targets.Select(t => t.ScheduleSessionId).OfType<int>().ToList();
            var sessions = await _sessions.GetAll().Where(s => sessionIds.Contains(s.Id)).ToListAsync();

            return new EmergencyAbsenceDetailsDto
            {
                Id = absence.Id,
                StartUtc = absence.StartUtc,
                EndUtc = absence.EndUtc,
                OriginalEndUtc = absence.OriginalEndUtc,
                IsCancelled = absence.IsCancelled,
                AppointmentCount = rows.Count,
                OpenCount = rows.Count(r => r.Outcome == null),
                Reason = absence.Reason,
                CreationTime = absence.CreationTime,
                CreatorName = Name(names, absence.CreatorUserId),
                ChangedAt = absence.ChangedAt,
                ChangedByName = Name(names, absence.ChangedByUserId),
                BranchNames = targets.Select(t => t.BranchId).OfType<int>().Select(id => branches[id]).ToList(),
                Sessions = sessions.ConvertAll(s => new AbsenceSessionDto
                {
                    BranchName = branches[s.BranchId],
                    DayOfWeek = s.IsOneDate ? null : s.DayOfWeek,
                    ValidFrom = s.ValidFrom,
                    StartTime = s.StartTime,
                    EndTime = s.EndTime
                }),
                Appointments = await ToDtosAsync(rows, branches, names)
            };
        }
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task<EmergencyAbsenceResultDto> CreateAsync(CreateEmergencyAbsenceDto input)
    {
        var doctorId = await CheckForWorkAsync();
        var result = await _manager.CreateAsync(doctorId, new AbsenceDetails(
            input.Reason,
            input.FromDate == null ? null : ToUtc(input.FromDate.Value, input.FromTime ?? TimeOnly.MinValue),
            ToEndUtc(input.ToDate.Value, input.ToTime),
            input.BranchIds,
            input.ScheduleSessionIds), input.ConfirmedAppointmentCount);

        return new EmergencyAbsenceResultDto
        {
            Id = result.EventId, AppointmentCount = result.AppointmentCount, PresentCount = result.PresentCount
        };
    }

    [UnitOfWork(IsDisabled = true)]
    public async Task<EndedAbsenceDto> EndAsync(EndEmergencyAbsenceDto input)
    {
        var doctorId = await CheckForWorkAsync();
        DateTime? end = input.ToDate == null ? null : ToEndUtc(input.ToDate.Value, input.ToTime);

        return new EndedAbsenceDto { RestoredCount = await _manager.EndAsync(doctorId, input.Id, end) };
    }

    private Task<int> CheckForWorkAsync()
    {
        return _transaction.ReadAsync(() => _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Schedule));
    }

    private static DateTime ToUtc(DateOnly date, TimeOnly time)
    {
        // Far outside every calendar of a clinic, where adding a day or a time zone would fail
        return date < ScheduleSession.MinDate || date > ScheduleSession.MaxDate
            ? DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc)
            : EgyptTime.ToUtcBoundary(date.ToDateTime(time));
    }

    /// <summary>Without a time, or at midnight, the day is over.</summary>
    private static DateTime ToEndUtc(DateOnly date, TimeOnly? time)
    {
        var isWholeDay = time == null || time == TimeOnly.MinValue;

        return isWholeDay && date < ScheduleSession.MaxDate
            ? ToUtc(date.AddDays(1), TimeOnly.MinValue)
            : ToUtc(date, isWholeDay ? TimeOnly.MaxValue : time.Value);
    }

    private async Task<List<AbsenceAppointmentDto>> ToDtosAsync(
        List<EmergencyClosureAppointment> rows, Dictionary<int, string> branches, IReadOnlyDictionary<long, string> names)
    {
        var ids = rows.ConvertAll(r => r.AppointmentId);
        var seesPatients = await IsGrantedAsync(PermissionNames.Clinic_Appointments_View);
        var seesPayments = await IsGrantedAsync(PermissionNames.Clinic_Payments_View);
        var appointments = await (
                from appointment in _appointments.GetAll()
                join patient in _patients.GetAll() on appointment.TenantPatientId equals patient.Id
                where ids.Contains(appointment.Id)
                select new { appointment.Id, appointment.PaymentStatus, patient.FullName })
            .ToDictionaryAsync(a => a.Id);
        var owing = (await _appointments.GetAll().Where(Appointment.OwesRefund)
            .Where(a => ids.Contains(a.Id)).Select(a => a.Id).ToListAsync()).ToHashSet();
        var rowIds = rows.ConvertAll(r => r.Id);
        var offers = (await _offers.GetAll().Where(o => rowIds.Contains(o.ClosureAppointmentId))
            .OrderBy(o => o.Id).ToListAsync()).ToLookup(o => o.ClosureAppointmentId);

        return rows.ConvertAll(r => new AbsenceAppointmentDto
        {
            AppointmentId = r.AppointmentId,
            PatientName = seesPatients ? appointments[r.AppointmentId].FullName : null,
            Old = new AbsencePlaceDto { BranchName = branches[r.OldBranchId], Date = r.OldDate, StartTime = r.OldStartTime },
            NotifiedAt = r.NotifiedAt,
            ContactedAt = r.ContactedAt,
            ContactedByName = Name(names, r.ContactedByUserId),
            Offers = offers[r.Id].Select(o => (o.BranchId, o.Date, o.StartTime)).Distinct()
                .Select(o => new AbsencePlaceDto { BranchName = branches[o.BranchId], Date = o.Date, StartTime = o.StartTime })
                .ToList(),
            Outcome = r.Outcome,
            DecidedAt = r.DecidedAt,
            DecidedBy = r.DecidedBy,
            DecidedByName = Name(names, r.DecidedByUserId),
            New = r.NewDate == null ? null : new AbsencePlaceDto
            {
                BranchName = branches[r.NewBranchId.Value], Date = r.NewDate.Value, StartTime = r.NewStartTime
            },
            PaymentStatus = seesPayments ? appointments[r.AppointmentId].PaymentStatus : null,
            OwesRefund = seesPayments && owing.Contains(r.AppointmentId)
        });
    }

    private static string Name(IReadOnlyDictionary<long, string> names, long? userId)
    {
        return userId == null ? null : names.GetValueOrDefault(userId.Value);
    }
}
