using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Linq.Extensions;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Doctors.Dto;
using Nabda.Dto;
using Nabda.Specialties;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>
/// For platform staff who check licences. A doctor's draft is not theirs to read, nor is a
/// rejected application until the doctor has corrected it and sent it again.
/// </summary>
[AbpAuthorize(PermissionNames.Platform_Doctors_ReviewLicense)]
public class DoctorReviewAppService : NabdaAppServiceBase, IDoctorReviewAppService
{
    private static readonly ApplicationStatus[] NotPublished =
    {
        ApplicationStatus.Draft, ApplicationStatus.LicenseReview, ApplicationStatus.LicenseRejected
    };

    private readonly DoctorReviewManager _reviewManager;
    private readonly DoctorApplicationManager _applicationManager;
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<DoctorApplication> _applications;
    private readonly IRepository<DoctorDocument, long> _documents;
    private readonly IRepository<DoctorProfileChange, long> _changes;
    private readonly IRepository<DoctorApplicationStatusHistory, long> _history;
    private readonly IRepository<Specialty> _specialties;

    public DoctorReviewAppService(
        DoctorReviewManager reviewManager,
        DoctorApplicationManager applicationManager,
        IRepository<Doctor> doctors,
        IRepository<DoctorApplication> applications,
        IRepository<DoctorDocument, long> documents,
        IRepository<DoctorProfileChange, long> changes,
        IRepository<DoctorApplicationStatusHistory, long> history,
        IRepository<Specialty> specialties)
    {
        _reviewManager = reviewManager;
        _applicationManager = applicationManager;
        _doctors = doctors;
        _applications = applications;
        _documents = documents;
        _changes = changes;
        _history = history;
        _specialties = specialties;
    }

    public async Task<PagedResultDto<DoctorReviewItemDto>> GetWaitingAsync(PagedRequestDto input)
    {
        var sent = _applications.GetAll().Where(a => a.Status == ApplicationStatus.LicenseReview)
            .Select(a => new
            {
                Kind = DoctorReviewKind.Application, a.Id, a.DoctorId,
                Since = _history.GetAll()
                    .Where(h => h.ApplicationId == a.Id && h.ToStatus == ApplicationStatus.LicenseReview)
                    .Max(h => h.CreationTime)
            });
        var documents = _documents.GetAll().Where(d => d.Status == DocumentStatus.Pending)
            .Join(_applications.GetAll().Where(a => !NotPublished.Contains(a.Status)), d => d.DoctorId, a => a.DoctorId,
                (d, a) => new { Kind = DoctorReviewKind.Document, a.Id, a.DoctorId, Since = d.CreationTime });
        var changes = _changes.GetAll().Where(c => c.Status == ProfileChangeStatus.Pending)
            .Join(_applications.GetAll(), c => c.DoctorId, a => a.DoctorId,
                (c, a) => new { Kind = DoctorReviewKind.ProfileChange, a.Id, a.DoctorId, Since = c.CreationTime });
        var query = sent.Concat(documents).Concat(changes);

        var totalCount = await query.CountAsync();
        var items = await query
            .Join(_doctors.GetAll(), w => w.DoctorId, d => d.Id, (w, d) => new DoctorReviewItemDto
            {
                Kind = w.Kind, ApplicationId = w.Id, DoctorName = d.FullName, WaitingSince = w.Since
            })
            .OrderBy(w => w.WaitingSince).ThenBy(w => w.ApplicationId)
            .PageBy(input)
            .ToListAsync();

        return new PagedResultDto<DoctorReviewItemDto>(totalCount, items);
    }

    public async Task<DoctorReviewDto> GetAsync(EntityDto input)
    {
        var application = await _applications.FirstOrDefaultAsync(
                a => a.Id == input.Id && a.Status != ApplicationStatus.Draft &&
                     a.Status != ApplicationStatus.LicenseRejected)
            ?? throw new EntityNotFoundException(typeof(DoctorApplication), input.Id);
        var doctor = await _doctors.GetAsync(application.DoctorId);
        var documents = await _applicationManager.GetDocumentsAsync(doctor.Id);
        var change = await _changes.FirstOrDefaultAsync(c =>
            c.DoctorId == doctor.Id && c.Status == ProfileChangeStatus.Pending);
        var specialties = await _specialties.GetAll()
            .Where(s => s.Id == doctor.SpecialtyId || (change != null && s.Id == change.NewSpecialtyId))
            .ToDictionaryAsync(s => s.Id);
        var history = await _history.GetAll().Where(h => h.ApplicationId == application.Id)
            .OrderByDescending(h => h.Id).Take(NabdaConsts.MaxPageSize).ToListAsync();
        var missing = await _applicationManager.GetMissingAsync(doctor, application);
        var specialty = specialties.GetValueOrDefault(doctor.SpecialtyId);
        var newSpecialty = change?.NewSpecialtyId == null ? null : specialties.GetValueOrDefault(change.NewSpecialtyId.Value);

        return new DoctorReviewDto
        {
            ApplicationId = application.Id,
            Status = application.Status,
            RowVersion = application.RowVersion,
            DoctorName = doctor.FullName,
            SpecialtyNameAr = specialty?.NameAr,
            SpecialtyNameEn = specialty?.NameEn,
            RequestedTitle = doctor.RequestedTitle,
            ApprovedTitle = doctor.ApprovedTitle,
            YearsOfExperience = doctor.YearsOfExperience,
            Qualifications = doctor.Qualifications,
            Bio = doctor.Bio,
            LicenseNumber = doctor.LicenseNumber,
            SyndicateNumber = doctor.SyndicateNumber,
            ProfileImageId = doctor.ProfileImageId,
            VerificationStatus = doctor.VerificationStatus,
            Documents = documents.Select(d => new ReviewDocumentDto
            {
                Id = d.Id, Type = d.Type, FileId = d.FileId, Number = d.Number, ExpiryDate = d.ExpiryDate,
                Status = d.Status, RejectReason = d.RejectReason, CreationTime = d.CreationTime
            }).ToList(),
            ProfileChange = change == null ? null : new ReviewProfileChangeDto
            {
                Id = change.Id, RowVersion = change.RowVersion, NewName = change.NewName,
                NewSpecialtyId = change.NewSpecialtyId, NewSpecialtyNameAr = newSpecialty?.NameAr,
                NewSpecialtyNameEn = newSpecialty?.NameEn, NewTitle = change.NewTitle,
                NewLicenseNumber = change.NewLicenseNumber, Status = change.Status, CreationTime = change.CreationTime
            },
            MissingRequirements = missing
                .Select(r => new PublishRequirementDto { Code = r.ToString(), Text = L($"PublishRequirement_{r}") })
                .ToList(),
            History = history.Select(h => new ReviewHistoryDto
            {
                FromStatus = h.FromStatus, ToStatus = h.ToStatus, Reason = h.Reason, UserId = h.CreatorUserId,
                CreationTime = h.CreationTime
            }).ToList()
        };
    }

    // The manager runs each decision in its own transaction.
    [UnitOfWork(IsDisabled = true)]
    public virtual Task AcceptApplicationAsync(AcceptApplicationInput input)
    {
        return _reviewManager.AcceptAsync(input.Id, input.RowVersion);
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual Task RejectApplicationAsync(RejectApplicationInput input)
    {
        return _reviewManager.RejectAsync(input.Id, input.RowVersion, input.Reason, input.DocumentIds);
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual Task AcceptDocumentAsync(EntityDto<long> input)
    {
        return _reviewManager.AcceptDocumentAsync(input.Id);
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual Task RejectDocumentAsync(RejectDocumentInput input)
    {
        return _reviewManager.RejectDocumentAsync(input.Id, input.Reason);
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual Task AcceptProfileChangeAsync(AcceptReviewInput input)
    {
        return _reviewManager.AcceptProfileChangeAsync(input.Id, input.RowVersion);
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual Task RejectProfileChangeAsync(RejectReviewInput input)
    {
        return _reviewManager.RejectProfileChangeAsync(input.Id, input.RowVersion, input.Reason);
    }
}
