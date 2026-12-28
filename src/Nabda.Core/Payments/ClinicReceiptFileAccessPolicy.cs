using Abp;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Nabda.Authorization;
using Nabda.Files;
using System.Threading.Tasks;

namespace Nabda.Payments;

/// <summary>The receipt of a transfer to a clinic: only its own staff who see payments.</summary>
public class ClinicReceiptFileAccessPolicy : IFileAccessPolicy
{
    private readonly IRepository<AppointmentPayment, long> _payments;
    private readonly IPermissionChecker _permissionChecker;

    public ClinicReceiptFileAccessPolicy(
        IRepository<AppointmentPayment, long> payments, IPermissionChecker permissionChecker)
    {
        _payments = payments;
        _permissionChecker = permissionChecker;
    }

    public FileCategory Category => FileCategory.ClinicReceipt;

    public async Task<bool> CanReadAsync(StoredFile file, long userId, int? tenantId)
    {
        return tenantId != null && file.TenantId == tenantId &&
               await _payments.CountAsync(p => p.ReceiptFileId == file.Id && p.TenantId == tenantId) == 1 &&
               await _permissionChecker.IsGrantedAsync(
                   new UserIdentifier(tenantId, userId), PermissionNames.Clinic_Payments_View);
    }
}
