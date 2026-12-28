using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Runtime.Session;
using Microsoft.EntityFrameworkCore;
using Nabda.Auditing;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Doctors;
using Nabda.Medical.Dto;
using Nabda.Patients;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Medical;

/// <inheritdoc cref="MedicalRecordAppService"/>
[AbpAuthorize(PermissionNames.Clinic_Medical_View)]
[DisableAuditing]
public class MedicalAttachmentAppService : NabdaAppServiceBase, IMedicalAttachmentAppService
{
    /// <summary>The list of one patient, whose titles already tell something. The ID is that of the patient.</summary>
    private const string AllAttachments = "MedicalAttachments";

    private readonly MedicalAttachmentManager _manager;
    private readonly DoctorAccess _doctorAccess;
    private readonly SensitiveAccessRecorder _recorder;
    private readonly IRepository<TenantPatient, long> _patients;
    private readonly IRepository<MedicalAttachment, long> _attachments;
    private readonly IRepository<MedicalVisit, long> _visits;
    private readonly IRepository<Appointment, long> _appointments;

    public MedicalAttachmentAppService(
        MedicalAttachmentManager manager,
        DoctorAccess doctorAccess,
        SensitiveAccessRecorder recorder,
        IRepository<TenantPatient, long> patients,
        IRepository<MedicalAttachment, long> attachments,
        IRepository<MedicalVisit, long> visits,
        IRepository<Appointment, long> appointments)
    {
        _manager = manager;
        _doctorAccess = doctorAccess;
        _recorder = recorder;
        _patients = patients;
        _attachments = attachments;
        _visits = visits;
        _appointments = appointments;
    }

    public async Task<ListResultDto<MedicalAttachmentDto>> GetAllAsync(EntityDto<long> input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Medical_View);
        await _patients.GetAsync(input.Id);
        var days =
            from visit in _visits.GetAll()
            join appointment in _appointments.GetAll() on visit.AppointmentId equals appointment.Id
            select new { visit.Id, appointment.LocalDate };
        var items = await _attachments.GetAll().AsNoTracking()
            .Where(a => a.TenantPatientId == input.Id && a.RemovedAt == null)
            .OrderByDescending(a => a.Id)
            .Select(a => new MedicalAttachmentDto
            {
                Id = a.Id,
                FileId = a.FileId,
                Title = a.Title,
                CreationTime = a.CreationTime,
                VisitDate = days.Where(d => d.Id == a.MedicalVisitId).Select(d => (DateOnly?)d.LocalDate).FirstOrDefault()
            })
            .ToListAsync();
        await _recorder.RecordAsync(AllAttachments, input.Id, SensitiveAccessLog.View);

        return new ListResultDto<MedicalAttachmentDto>(items);
    }

    /// <summary>Also if the plan no longer includes attachments.</summary>
    [AbpAuthorize(PermissionNames.Clinic_Medical_Edit)]
    public async Task DiscardAsync(DiscardMedicalAttachmentInput input)
    {
        await _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Medical_Edit);
        await _manager.RemoveAsync(input.Id, input.Reason, AbpSession.GetUserId());
        await _recorder.RecordAsync(nameof(MedicalAttachment), input.Id, SensitiveAccessLog.Update);
    }
}
