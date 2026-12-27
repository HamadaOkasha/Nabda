using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Nabda.Doctors.Dto;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>
/// The signed-in doctor's own application. It takes no ID of a doctor or an application: an account without a
/// doctor profile gets 404. Files are uploaded through DoctorUploadController.
/// </summary>
/// <remarks>Nothing is audited: the inputs are personal data.</remarks>
[AbpAuthorize]
[DisableAuditing]
public class DoctorApplicationAppService : NabdaAppServiceBase, IDoctorApplicationAppService
{
    private readonly DoctorApplicationManager _applicationManager;
    private readonly DoctorDocumentManager _documentManager;
    private readonly DoctorProfileChangeManager _changeManager;

    public DoctorApplicationAppService(
        DoctorApplicationManager applicationManager,
        DoctorDocumentManager documentManager,
        DoctorProfileChangeManager changeManager)
    {
        _applicationManager = applicationManager;
        _documentManager = documentManager;
        _changeManager = changeManager;
    }

    public async Task<DoctorApplicationDto> GetAsync()
    {
        var (doctor, application) = await _applicationManager.GetAsync(AbpSession.GetUserId());
        var documents = await _applicationManager.GetDocumentsAsync(doctor.Id);
        var missing = await _applicationManager.GetMissingAsync(doctor, application);

        return new DoctorApplicationDto
        {
            FullName = doctor.FullName,
            SpecialtyId = doctor.SpecialtyId,
            RequestedTitle = doctor.RequestedTitle,
            YearsOfExperience = doctor.YearsOfExperience,
            Qualifications = doctor.Qualifications,
            Bio = doctor.Bio,
            ContactEmail = doctor.ContactEmail,
            ProfileImageId = doctor.ProfileImageId,
            Status = application.Status,
            RejectReason = application.RejectReason,
            AgreementVersion = application.AgreementVersion,
            AgreementAcceptedAt = application.AgreementAcceptedAt,
            LastProfileChange = ProfileChangeDto.From(await _changeManager.FindLastAsync(doctor.Id)),
            Documents = documents.Select(DoctorDocumentDto.From).ToList(),
            MissingRequirements = ToDtos(missing)
        };
    }

    // The manager runs each change in its own transaction.
    [UnitOfWork(IsDisabled = true)]
    public virtual Task UpdateProfileAsync(UpdateDoctorProfileInput input)
    {
        return _applicationManager.UpdateProfileAsync(AbpSession.GetUserId(), new DoctorProfile
        {
            FullName = input.FullName,
            SpecialtyId = input.SpecialtyId,
            RequestedTitle = input.RequestedTitle,
            YearsOfExperience = input.YearsOfExperience,
            Qualifications = input.Qualifications,
            Bio = input.Bio,
            ContactEmail = input.ContactEmail
        });
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual Task RequestProfileChangeAsync(RequestProfileChangeInput input)
    {
        return _changeManager.RequestAsync(AbpSession.GetUserId(), new ProfileChangeRequest(
            input.FullName, input.SpecialtyId, input.Title, input.LicenseNumber));
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual Task CancelProfileChangeAsync()
    {
        return _changeManager.CancelAsync(AbpSession.GetUserId());
    }

    public Task<AgreementDto> GetAgreementAsync()
    {
        return Task.FromResult(new AgreementDto
        {
            Version = DataProcessingAgreement.CurrentVersion,
            Text = DataProcessingAgreement.Text
        });
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual Task AcceptAgreementAsync(AcceptAgreementInput input)
    {
        return _applicationManager.AcceptAgreementAsync(AbpSession.GetUserId(), input.Version);
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual Task RemovePhotoAsync()
    {
        return _documentManager.RemovePhotoAsync(AbpSession.GetUserId());
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual async Task<RequestPublishOutput> RequestPublishAsync()
    {
        var missing = await _applicationManager.RequestPublishAsync(AbpSession.GetUserId());

        return new RequestPublishOutput { Submitted = missing.Count == 0, MissingRequirements = ToDtos(missing) };
    }

    private List<PublishRequirementDto> ToDtos(IEnumerable<PublishRequirement> requirements)
    {
        return requirements
            .Select(r => new PublishRequirementDto { Code = r.ToString(), Text = L($"PublishRequirement_{r}") })
            .ToList();
    }
}
