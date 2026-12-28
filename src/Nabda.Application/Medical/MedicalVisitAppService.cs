using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Linq.Extensions;
using Microsoft.EntityFrameworkCore;
using Nabda.Auditing;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Medical.Dto;
using Nabda.Patients;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Medical;

/// <inheritdoc cref="MedicalRecordAppService"/>
[AbpAuthorize(PermissionNames.Clinic_Medical_View)]
[DisableAuditing]
public class MedicalVisitAppService : NabdaAppServiceBase, IMedicalVisitAppService
{
    private const string Subject = nameof(MedicalVisit);

    private const string MedicalRecordSubject = nameof(MedicalRecord);

    /// <summary>All visits of one patient. The ID is that of the patient.</summary>
    private const string AllVisits = "MedicalVisits";

    private readonly MedicalVisitManager _manager;
    private readonly MedicalRecordManager _recordManager;
    private readonly DoctorAccess _doctorAccess;
    private readonly SensitiveAccessRecorder _recorder;
    private readonly MedicalAuthors _authors;
    private readonly MedicalPlan _plan;
    private readonly IRepository<TenantPatient, long> _patients;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<MedicalVisit, long> _visits;
    private readonly IRepository<MedicalVisitVersion, long> _versions;

    public MedicalVisitAppService(
        MedicalVisitManager manager,
        MedicalRecordManager recordManager,
        DoctorAccess doctorAccess,
        SensitiveAccessRecorder recorder,
        MedicalAuthors authors,
        MedicalPlan plan,
        IRepository<TenantPatient, long> patients,
        IRepository<Appointment, long> appointments,
        IRepository<Branch> branches,
        IRepository<MedicalVisit, long> visits,
        IRepository<MedicalVisitVersion, long> versions)
    {
        _manager = manager;
        _recordManager = recordManager;
        _doctorAccess = doctorAccess;
        _recorder = recorder;
        _authors = authors;
        _plan = plan;
        _patients = patients;
        _appointments = appointments;
        _branches = branches;
        _visits = visits;
        _versions = versions;
    }

    public async Task<PagedResultDto<MedicalVisitDto>> GetAllAsync(GetMedicalVisitsInput input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Medical_View);
        await _patients.GetAsync(input.PatientId);
        var query = Current().Where(v => v.Visit.TenantPatientId == input.PatientId);
        var count = await query.CountAsync();
        var rows = await query
            .OrderByDescending(v => v.Appointment.LocalDate).ThenByDescending(v => v.Visit.Id)
            .PageBy(input).ToListAsync();
        var branches = await GetBranchNamesAsync(rows.Select(r => r.Appointment.BranchId));
        await _recorder.RecordAsync(AllVisits, input.PatientId, SensitiveAccessLog.View);

        return new PagedResultDto<MedicalVisitDto>(count, rows.ConvertAll(r => ToDto(r, branches)));
    }

    public async Task<AppointmentVisitDto> GetForAppointmentAsync(EntityDto<long> input)
    {
        var doctorId = await _doctorAccess.CheckAsync(PermissionNames.Clinic_Medical_View);
        var appointment = await _appointments.GetAsync(input.Id);
        var patient = await _patients.GetAsync(appointment.TenantPatientId);
        var record = await _recordManager.FindAsync(patient.Id);
        var row = await Current().FirstOrDefaultAsync(v => v.Appointment.Id == input.Id)
            ?? new Row { Appointment = appointment, Visit = new MedicalVisit(), Version = new MedicalVisitVersion() };
        var branches = await GetBranchNamesAsync(new[] { appointment.BranchId });
        await _recorder.RecordAsync(MedicalRecordSubject, patient.Id, SensitiveAccessLog.View);
        if (row.Visit.Id != 0)
        {
            await _recorder.RecordAsync(Subject, row.Visit.Id, SensitiveAccessLog.View);
        }

        return new AppointmentVisitDto
        {
            PatientId = patient.Id,
            PatientName = patient.FullName,
            PatientAge = PatientAge.On(patient.DateOfBirth, appointment.LocalDate),
            Allergies = record?.Allergies,
            ChronicDiseases = record?.ChronicDiseases,
            CurrentMedications = record?.CurrentMedications,
            CanWrite = await PermissionChecker.IsGrantedAsync(PermissionNames.Clinic_Medical_Edit)
                && await _doctorAccess.IsOpenForWorkAsync(doctorId)
                && await _plan.IncludesRecordsAsync() && await _manager.CanWriteAsync(appointment),
            LastFollowUpDate = await _manager.GetLastFollowUpDateAsync(appointment, row.Visit.RecommendedFollowUpDate),
            Visit = ToDto(row, branches)
        };
    }

    [AbpAuthorize(PermissionNames.Clinic_Medical_Edit)]
    public async Task<SavedVersionDto> SaveAsync(SaveMedicalVisitInput input)
    {
        await _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Medical_Edit);
        await _plan.RequireRecordsAsync();
        var visit = await _manager.SaveAsync(
            input.AppointmentId, input.VersionNumber,
            new MedicalVisitText(
                input.Complaint, input.Diagnosis, input.Notes, input.Treatment,
                input.Medicines?.ConvertAll(m => new Medicine(m.Name, m.Instructions)),
                input.Recommendations, input.RecommendedFollowUpDate));
        await _recorder.RecordAsync(Subject, visit.Id, SensitiveAccessLog.Update);

        return new SavedVersionDto { Id = visit.Id, VersionNumber = visit.VersionNumber };
    }

    [AbpAuthorize(PermissionNames.Clinic_Medical_Edit)]
    public async Task VoidAsync(VoidMedicalVisitInput input)
    {
        await _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Medical_Edit);
        // Also after a smaller plan: a visit of the wrong patient must not stay
        await _manager.VoidAsync(input.Id, input.VersionNumber, input.Reason);
        await _recorder.RecordAsync(Subject, input.Id, SensitiveAccessLog.Update);
    }

    public async Task<ListResultDto<MedicalVisitVersionDto>> GetVersionsAsync(EntityDto<long> input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Medical_View);
        await _visits.GetAsync(input.Id);
        var versions = await _versions.GetAll().AsNoTracking().Where(v => v.MedicalVisitId == input.Id)
            .OrderByDescending(v => v.VersionNumber).ToListAsync();
        var names = await _authors.GetNamesAsync(versions.Select(v => v.CreatorUserId));
        await _recorder.RecordAsync(Subject, input.Id, SensitiveAccessLog.View);

        return new ListResultDto<MedicalVisitVersionDto>(versions.ConvertAll(v =>
        {
            var dto = new MedicalVisitVersionDto
            {
                VersionNumber = v.VersionNumber,
                Time = v.CreationTime,
                UserName = names.GetValueOrDefault(v.CreatorUserId ?? 0),
                IsVoided = v.IsVoided,
                VoidReason = v.VoidReason
            };
            Fill(dto, v);
            return dto;
        }));
    }

    private class Row
    {
        public MedicalVisit Visit { get; set; }

        public MedicalVisitVersion Version { get; set; }

        public Appointment Appointment { get; set; }
    }

    private IQueryable<Row> Current()
    {
        return from visit in _visits.GetAll().AsNoTracking()
            join version in _versions.GetAll().AsNoTracking()
                on new { visit.Id, visit.VersionNumber } equals new { Id = version.MedicalVisitId, version.VersionNumber }
            join appointment in _appointments.GetAll().AsNoTracking() on visit.AppointmentId equals appointment.Id
            select new Row { Visit = visit, Version = version, Appointment = appointment };
    }

    private Task<Dictionary<int, string>> GetBranchNamesAsync(IEnumerable<int> ids)
    {
        var wanted = ids.Distinct().ToList();

        return _branches.GetAll().Where(b => wanted.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name);
    }

    private static MedicalVisitDto ToDto(Row row, IReadOnlyDictionary<int, string> branches)
    {
        var dto = new MedicalVisitDto
        {
            Id = row.Visit.Id,
            AppointmentId = row.Appointment.Id,
            Date = row.Appointment.LocalDate,
            BranchName = branches.GetValueOrDefault(row.Appointment.BranchId),
            ServiceName = row.Appointment.ServiceName,
            VersionNumber = row.Visit.VersionNumber,
            IsVoided = row.Visit.IsVoided,
            VoidReason = row.Version.VoidReason
        };
        Fill(dto, row.Version);

        return dto;
    }

    private static void Fill(MedicalVisitTextDto dto, MedicalVisitVersion version)
    {
        dto.Complaint = version.Complaint;
        dto.Diagnosis = version.Diagnosis;
        dto.Notes = version.Notes;
        dto.Treatment = version.Treatment;
        dto.Medicines = MedicalVisitManager.ReadMedicines(version.MedicinesJson)
            .Select(m => new MedicineDto { Name = m.Name, Instructions = m.Instructions }).ToList();
        dto.Recommendations = version.Recommendations;
        dto.RecommendedFollowUpDate = version.RecommendedFollowUpDate;
    }
}
