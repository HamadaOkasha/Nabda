using Abp;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Nabda.Authorization;
using Nabda.Files;
using System.Threading.Tasks;

namespace Nabda.Medical;

/// <summary>A medical attachment: only the clinic's own staff who may read medical records. Never platform staff.</summary>
public class MedicalAttachmentFileAccessPolicy : IFileAccessPolicy
{
    private readonly IRepository<MedicalAttachment, long> _attachments;
    private readonly IPermissionChecker _permissionChecker;

    public MedicalAttachmentFileAccessPolicy(
        IRepository<MedicalAttachment, long> attachments, IPermissionChecker permissionChecker)
    {
        _attachments = attachments;
        _permissionChecker = permissionChecker;
    }

    public FileCategory Category => FileCategory.MedicalAttachment;

    public async Task<bool> CanReadAsync(StoredFile file, long userId, int? tenantId)
    {
        return tenantId != null && file.TenantId == tenantId &&
               await _attachments.CountAsync(a => a.FileId == file.Id && a.TenantId == tenantId && a.RemovedAt == null) == 1 &&
               await _permissionChecker.IsGrantedAsync(
                   new UserIdentifier(tenantId, userId), PermissionNames.Clinic_Medical_View);
    }
}
