using Abp.Authorization;
using Abp.Dependency;
using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Nabda.Auditing;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Bookings.Dto;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Medical;
using Nabda.Medical.Dto;
using Nabda.Offline.Dto;
using Nabda.Patients;
using Nabda.Payments;
using Nabda.Queue;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Services.Dto;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Offline;

/// <summary>Collects what one user may take along on one device, and nothing else.</summary>
public class OfflinePackages : ITransientDependency
{
    public const int DaysAhead = 7;

    private const int LastVisits = 3;

    private static readonly string[] OfflinePermissions =
    {
        PermissionNames.Clinic_Queue, PermissionNames.Clinic_Appointments_Create, PermissionNames.Clinic_Payments_Verify,
        PermissionNames.Clinic_Medical_Edit
    };

    private readonly DoctorAccess _doctorAccess;
    private readonly IPermissionChecker _permissions;
    private readonly ClinicPatients _patients;
    private readonly AvailabilityManager _availability;
    private readonly ProcedureRules _procedures;
    private readonly MedicalPlan _plan;
    private readonly MedicalRecordManager _recordManager;
    private readonly MedicalVisitManager _visitManager;
    private readonly SensitiveAccessRecorder _recorder;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<QueueEntry, long> _entries;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<Service> _services;
    private readonly IRepository<DoctorSettings> _settings;
    private readonly IRepository<AppointmentPayment, long> _payments;
    private readonly IRepository<PaymentRefund, long> _refunds;
    private readonly MedicalVisitReader _visits;

    public OfflinePackages(
        DoctorAccess doctorAccess,
        IPermissionChecker permissions,
        ClinicPatients patients,
        AvailabilityManager availability,
        ProcedureRules procedures,
        MedicalPlan plan,
        MedicalRecordManager recordManager,
        MedicalVisitManager visitManager,
        SensitiveAccessRecorder recorder,
        IRepository<Appointment, long> appointments,
        IRepository<QueueEntry, long> entries,
        IRepository<ScheduleSession> sessions,
        IRepository<Branch> branches,
        IRepository<Service> services,
        IRepository<DoctorSettings> settings,
        IRepository<AppointmentPayment, long> payments,
        IRepository<PaymentRefund, long> refunds,
        MedicalVisitReader visits)
    {
        _doctorAccess = doctorAccess;
        _permissions = permissions;
        _patients = patients;
        _availability = availability;
        _procedures = procedures;
        _plan = plan;
        _recordManager = recordManager;
        _visitManager = visitManager;
        _recorder = recorder;
        _appointments = appointments;
        _entries = entries;
        _sessions = sessions;
        _branches = branches;
        _services = services;
        _settings = settings;
        _payments = payments;
        _refunds = refunds;
        _visits = visits;
    }

    public async Task<OfflinePackageDto> CreateAsync(RegisteredDevice device)
    {
        var doctorId = await _doctorAccess.CheckAsync(
            PermissionNames.Clinic_Queue, PermissionNames.Clinic_Appointments_View);
        var now = device.PackageIssuedAt.Value;
        var today = EgyptTime.Today(now);
        var to = today.AddDays(DaysAhead);

        var branches = await _branches.GetAll().Where(b => b.OwnerDoctorId == doctorId)
            .ToDictionaryAsync(b => b.Id, b => b.Name);
        var sessions = await _sessions.GetAll().AsNoTracking()
            .Where(s => s.OwnerDoctorId == doctorId && (device.BranchId == null || s.BranchId == device.BranchId))
            .ToListAsync();
        var appointments = await GetAppointmentsAsync(device.BranchId, today.AddDays(-1), to);
        var days = sessions
            .SelectMany(s => Enumerable.Range(-1, DaysAhead + 2).Select(d => (Session: s, Date: today.AddDays(d))))
            .Where(s => s.Date >= today || QueueManager.IsToday(s.Session, s.Date, now))
            // Its days may have changed since the appointments were made
            .Where(s => s.Session.OccursOn(s.Date) ||
                        appointments.Any(a => a.ScheduleSessionId == s.Session.Id && a.SessionDate == s.Date))
            .OrderBy(s => s.Date).ThenBy(s => s.Session.StartTime).ThenBy(s => s.Session.Id)
            .Select(s => new OfflineSessionDto
            {
                ScheduleSessionId = s.Session.Id,
                Date = s.Date,
                BranchId = s.Session.BranchId,
                BranchName = branches.GetValueOrDefault(s.Session.BranchId),
                StartTime = s.Session.StartTime,
                EndTime = s.Session.EndTime,
                EndUtc = ScheduleSession.GetEndUtc(s.Session, s.Date),
                Mode = s.Session.Mode,
                IsToday = QueueManager.IsToday(s.Session, s.Date, now)
            })
            .ToList();
        // Of yesterday only the sessions that still run
        appointments = appointments
            .Where(a => days.Any(d => d.ScheduleSessionId == a.ScheduleSessionId && d.Date == a.SessionDate)).ToList();

        var package = new OfflinePackageDto
        {
            IssuedAt = now,
            Today = today,
            LateAfterMinutes = (await _settings.FirstOrDefaultAsync(s => true) ?? new DoctorSettings()).LateAfterMinutes,
            Permissions = new List<string>(),
            Sessions = days,
            Appointments = appointments
        };
        foreach (var permission in OfflinePermissions)
        {
            if (await _permissions.IsGrantedAsync(permission))
            {
                package.Permissions.Add(permission);
            }
        }

        if (device.CanBook && await _permissions.IsGrantedAsync(PermissionNames.Clinic_Appointments_Create))
        {
            await AddPlacesAsync(package, doctorId, device.BranchId.Value, now, today, to);
        }

        // Only a doctor can have this permission, while others may be allowed to read records online
        if (await _permissions.IsGrantedAsync(PermissionNames.Clinic_Medical_Edit) && await _plan.IncludesRecordsAsync())
        {
            var ofToday = appointments
                .Where(a => days.Any(d => d.IsToday && d.ScheduleSessionId == a.ScheduleSessionId && d.Date == a.SessionDate))
                .ToList();
            package.Records = await GetRecordsAsync(
                ofToday.Select(a => a.PatientId).Distinct().ToList(), branches, now);
            foreach (var appointment in ofToday)
            {
                appointment.LastFollowUpDate = await _visitManager.GetLastFollowUpDateAsync(
                    await _appointments.GetAsync(appointment.AppointmentId),
                    package.Records.Single(r => r.PatientId == appointment.PatientId).Visits
                        .FirstOrDefault(v => v.AppointmentId == appointment.AppointmentId)?.RecommendedFollowUpDate);
            }
        }

        return package;
    }

    private async Task<List<OfflineAppointmentDto>> GetAppointmentsAsync(int? branchId, DateOnly first, DateOnly last)
    {
        var seesPhones = await _permissions.IsGrantedAsync(PermissionNames.Clinic_Patients_View);
        var seesPayments = await _permissions.IsGrantedAsync(PermissionNames.Clinic_Payments_View);
        var patients = await _patients.GetAllAsync();
        var rows = await (
                from appointment in _appointments.GetAll().AsNoTracking()
                where appointment.SessionDate >= first && appointment.SessionDate <= last &&
                      (branchId == null || appointment.BranchId == branchId) &&
                      appointment.Status != AppointmentStatus.CancelledByDoctor &&
                      appointment.Status != AppointmentStatus.CancelledByPatient &&
                      appointment.Status != AppointmentStatus.ReschedulingPending
                join patient in patients on appointment.TenantPatientId equals patient.Id
                join entry in _entries.GetAll().AsNoTracking() on appointment.Id equals entry.AppointmentId into entries
                from entry in entries.DefaultIfEmpty()
                orderby appointment.SessionDate, appointment.StartUtc, appointment.Id
                select new { appointment, patient.FullName, patient.Phone, entry })
            .ToListAsync();
        var paid = seesPayments ? await GetPaidAsync(first, last) : new Dictionary<long, decimal>();

        return rows.ConvertAll(r =>
        {
            // Someone who left may have an appointment in another session by now
            var entry = r.entry?.IsFor(r.appointment.ScheduleSessionId, r.appointment.SessionDate) == true ? r.entry : null;
            var dto = new OfflineAppointmentDto
            {
                PatientId = r.appointment.TenantPatientId,
                PatientPhone = seesPhones ? r.Phone : null,
                ScheduleSessionId = r.appointment.ScheduleSessionId,
                SessionDate = r.appointment.SessionDate,
                Date = r.appointment.LocalDate,
                StartUtc = r.appointment.StartUtc,
                Price = seesPayments ? r.appointment.TotalPrice : null,
                Paid = seesPayments ? paid.GetValueOrDefault(r.appointment.Id) : null
            };
            QueueAppService.Fill(dto, r.appointment, r.FullName, entry);

            return dto;
        });
    }

    private async Task<Dictionary<long, decimal>> GetPaidAsync(DateOnly first, DateOnly last)
    {
        var payments = await (
                from payment in _payments.GetAll()
                where payment.Status == AppointmentPaymentReview.Accepted
                join appointment in _appointments.GetAll() on payment.AppointmentId equals appointment.Id
                where appointment.SessionDate >= first && appointment.SessionDate <= last
                select new
                {
                    payment.AppointmentId,
                    payment.Amount,
                    Refunded = _refunds.GetAll().Where(r => r.AppointmentPaymentId == payment.Id).Sum(r => (decimal?)r.Amount)
                })
            .ToListAsync();

        return payments.GroupBy(p => p.AppointmentId)
            .ToDictionary(p => p.Key, p => p.Sum(x => x.Amount - (x.Refunded ?? 0)));
    }

    private async Task AddPlacesAsync(
        OfflinePackageDto package, int doctorId, int branchId, DateTime now, DateOnly today, DateOnly to)
    {
        var services = await _services.GetAll().AsNoTracking()
            .Where(s => s.OwnerDoctorId == doctorId && s.IsActive).OrderBy(s => s.Id).ToListAsync();
        var requirements = await _procedures.GetAsync(services);
        package.Services = new List<OfflineServiceDto>();
        package.Places = new List<OfflinePlaceDto>();
        package.Consent = new PatientConsentDto { Version = ConsentText.CurrentVersion, Text = ConsentText.Text };
        foreach (var service in services)
        {
            var (request, _) = await _availability.LoadAsync(new AvailabilityQuery(
                doctorId, branchId, service.Id, today, to, SlotChannel.Clinic, now));
            if (!request.Service.BranchIds.Contains(branchId))
            {
                continue;
            }

            package.Services.Add(new OfflineServiceDto
            {
                Id = service.Id,
                NameAr = service.NameAr,
                NameEn = service.NameEn,
                Price = service.Price,
                Requirements = ProcedureRequirementDto.Of(requirements.GetValueOrDefault(service.Id)),
                BranchIds = [branchId],
                ScheduleSessionIds = request.Sessions
                    .Where(s => s.Services.Count == 0 || s.Services.Any(x => x.ServiceId == service.Id))
                    .Select(s => s.Id).ToList()
            });
            package.Places.AddRange(SlotCalculator.GetSlots(request, today, to)
                .Where(s => s.IsAvailable && SlotCalculator.IsClinicPlace(request, s))
                .Select(s => new OfflinePlaceDto
                {
                    ServiceId = service.Id,
                    ScheduleSessionId = s.ScheduleSessionId,
                    SessionDate = s.SessionDate,
                    Date = s.Date,
                    StartTime = s.StartTime,
                    StartUtc = s.StartUtc,
                    BlockedUntilUtc = s.BlockedUntilUtc
                }));
            foreach (var day in package.Sessions)
            {
                // The same whichever service asks
                var session = request.Sessions.FirstOrDefault(s => s.Id == day.ScheduleSessionId);
                day.FreePlaces = session == null
                    ? day.FreePlaces
                    : Math.Max(0, SlotCalculator.CountFreeClinicPlaces(request, session, day.Date));
            }
        }
    }

    private async Task<List<OfflineRecordDto>> GetRecordsAsync(
        List<long> patientIds, IReadOnlyDictionary<int, string> branches, DateTime now)
    {
        var records = new List<OfflineRecordDto>();
        foreach (var patientId in patientIds)
        {
            var record = await _recordManager.FindAsync(patientId);
            var visits = await _visits.GetCurrent().Where(v => v.Visit.TenantPatientId == patientId)
                .OrderByDescending(v => v.Appointment.LocalDate).ThenByDescending(v => v.Visit.Id)
                .Take(LastVisits + 1).ToListAsync();
            records.Add(new OfflineRecordDto
            {
                PatientId = patientId,
                History = record?.History,
                ChronicDiseases = record?.ChronicDiseases,
                Allergies = record?.Allergies,
                CurrentMedications = record?.CurrentMedications,
                Notes = record?.Notes,
                Visits = visits.ConvertAll(v => v.ToDto(branches))
            });
        }

        // Once a day: the device renews its package every few minutes
        await _recorder.RecordNewAsync(
            nameof(MedicalRecord), patientIds, SensitiveAccessLog.Download,
            EgyptTime.ToUtcBoundary(EgyptTime.Today(now).ToDateTime(TimeOnly.MinValue)));

        return records;
    }
}
