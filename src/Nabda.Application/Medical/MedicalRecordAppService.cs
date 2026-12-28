using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Runtime.Session;
using Microsoft.EntityFrameworkCore;
using Nabda.Auditing;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.Medical.Dto;
using Nabda.Patients;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Medical;

/// <summary>
/// The history of the clinic's own patients. Each reading and change is written down in the sensitive access log, and the
/// text never goes into the ordinary one.
/// </summary>
[AbpAuthorize(PermissionNames.Clinic_Medical_View)]
[DisableAuditing]
public class MedicalRecordAppService : NabdaAppServiceBase, IMedicalRecordAppService
{
    private const string Subject = nameof(MedicalRecord);

    private readonly MedicalRecordManager _manager;
    private readonly DoctorAccess _doctorAccess;
    private readonly SensitiveAccessRecorder _recorder;
    private readonly MedicalAuthors _authors;
    private readonly MedicalPlan _plan;
    private readonly IRepository<TenantPatient, long> _patients;
    private readonly IRepository<MedicalRecord, long> _records;
    private readonly IRepository<MedicalRecordVersion, long> _versions;

    public MedicalRecordAppService(
        MedicalRecordManager manager,
        DoctorAccess doctorAccess,
        SensitiveAccessRecorder recorder,
        MedicalAuthors authors,
        MedicalPlan plan,
        IRepository<TenantPatient, long> patients,
        IRepository<MedicalRecord, long> records,
        IRepository<MedicalRecordVersion, long> versions)
    {
        _manager = manager;
        _doctorAccess = doctorAccess;
        _recorder = recorder;
        _authors = authors;
        _plan = plan;
        _patients = patients;
        _records = records;
        _versions = versions;
    }

    public async Task<MedicalRecordDto> GetAsync(EntityDto<long> input)
    {
        await CheckReadAsync(input.Id);
        var version = await _manager.FindAsync(input.Id);
        await _recorder.RecordAsync(Subject, input.Id, SensitiveAccessLog.View);
        var dto = new MedicalRecordDto { VersionNumber = version?.VersionNumber ?? 0, ChangedAt = version?.CreationTime };
        Fill(dto, version);

        return dto;
    }

    [AbpAuthorize(PermissionNames.Clinic_Medical_Edit)]
    public async Task<SavedVersionDto> SaveAsync(SaveMedicalRecordInput input)
    {
        await _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Medical_Edit);
        await _plan.RequireRecordsAsync();
        var number = await _manager.SaveAsync(
            AbpSession.GetTenantId(), input.PatientId, input.VersionNumber,
            new MedicalRecordText(
                input.History, input.ChronicDiseases, input.Allergies, input.CurrentMedications, input.Notes));
        await _recorder.RecordAsync(Subject, input.PatientId, SensitiveAccessLog.Update);

        return new SavedVersionDto { Id = input.PatientId, VersionNumber = number };
    }

    public async Task<ListResultDto<MedicalRecordVersionDto>> GetVersionsAsync(EntityDto<long> input)
    {
        await CheckReadAsync(input.Id);
        var versions = await (
                from record in _records.GetAll()
                where record.TenantPatientId == input.Id
                join version in _versions.GetAll() on record.Id equals version.MedicalRecordId
                orderby version.VersionNumber descending
                select version)
            .AsNoTracking().ToListAsync();
        var names = await _authors.GetNamesAsync(versions.Select(v => v.CreatorUserId));
        await _recorder.RecordAsync(Subject, input.Id, SensitiveAccessLog.View);

        return new ListResultDto<MedicalRecordVersionDto>(versions.Select(v =>
        {
            var dto = new MedicalRecordVersionDto
            {
                VersionNumber = v.VersionNumber,
                Time = v.CreationTime,
                UserName = names.GetValueOrDefault(v.CreatorUserId ?? 0)
            };
            Fill(dto, v);
            return dto;
        }).ToList());
    }

    private async Task CheckReadAsync(long patientId)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Medical_View);
        await _patients.GetAsync(patientId);
    }

    private static void Fill(MedicalRecordTextDto dto, MedicalRecordVersion version)
    {
        dto.History = version?.History;
        dto.ChronicDiseases = version?.ChronicDiseases;
        dto.Allergies = version?.Allergies;
        dto.CurrentMedications = version?.CurrentMedications;
        dto.Notes = version?.Notes;
    }
}
