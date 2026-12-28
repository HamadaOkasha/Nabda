using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Abp.UI;
using Nabda.Files;
using System.IO;
using System.Threading.Tasks;

namespace Nabda.Medical;

public class MedicalAttachmentManager : DomainService
{
    private readonly MedicalLock _lock;
    private readonly StoredFileManager _files;
    private readonly IRepository<MedicalAttachment, long> _attachments;
    private readonly IRepository<MedicalVisit, long> _visits;

    public MedicalAttachmentManager(
        MedicalLock @lock,
        StoredFileManager files,
        IRepository<MedicalAttachment, long> attachments,
        IRepository<MedicalVisit, long> visits)
    {
        _lock = @lock;
        _files = files;
        _attachments = attachments;
        _visits = visits;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <param name="visitId">Null if it belongs to no visit.</param>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<MedicalAttachment> AddAsync(
        StoredFileOwner owner, long tenantPatientId, long? visitId, string title, Stream content)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new UserFriendlyException(L("AttachmentTitleRequired"));
        }

        await _lock.TakeAsync(tenantPatientId);
        if (visitId != null && await _visits.CountAsync(v => v.Id == visitId && v.TenantPatientId == tenantPatientId) == 0)
        {
            throw new EntityNotFoundException(typeof(MedicalVisit), visitId);
        }

        if (await _attachments.CountAsync(a => a.TenantPatientId == tenantPatientId && a.RemovedAt == null)
            >= MedicalAttachment.MaxCount)
        {
            throw new UserFriendlyException(L("AttachmentsTooMany", MedicalAttachment.MaxCount));
        }

        var file = await _files.SaveAsync(content, FileCategory.MedicalAttachment, owner);
        var attachment = new MedicalAttachment
        {
            TenantId = owner.TenantId.Value,
            TenantPatientId = tenantPatientId,
            MedicalVisitId = visitId,
            FileId = file.Id,
            Title = title.Trim()
        };
        await _attachments.InsertAndGetIdAsync(attachment);

        return attachment;
    }

    /// <summary>Nobody can open it any more. The row and the file stay, so that the clinic can answer for what was removed.</summary>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task RemoveAsync(long id, string reason, long userId)
    {
        var attachment = await _attachments.GetAsync(id);
        if (attachment.RemovedAt != null)
        {
            return;
        }

        attachment.RemovedAt = Clock.Now;
        attachment.RemovedByUserId = userId;
        attachment.RemovedReason = reason.Trim();
    }
}
