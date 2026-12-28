using Abp;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.Files;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

/// <summary>The receipt of a transfer to Nabda: the doctor who sent it, and employees who confirm payments.</summary>
public class PlatformReceiptFileAccessPolicy : IFileAccessPolicy
{
    private readonly IRepository<PaymentRequest, long> _requests;
    private readonly IRepository<Doctor> _doctors;
    private readonly IPermissionChecker _permissionChecker;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public PlatformReceiptFileAccessPolicy(
        IRepository<PaymentRequest, long> requests,
        IRepository<Doctor> doctors,
        IPermissionChecker permissionChecker,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _requests = requests;
        _doctors = doctors;
        _permissionChecker = permissionChecker;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public FileCategory Category => FileCategory.PlatformReceipt;

    public async Task<bool> CanReadAsync(StoredFile file, long userId, int? tenantId)
    {
        using (_unitOfWorkManager.Current.SetTenantId(null))
        {
            var request = await _requests.FirstOrDefaultAsync(r => r.ReceiptFileId == file.Id);
            if (request == null)
            {
                return false;
            }

            // User IDs are unique across the platform and its clinics
            if (await _doctors.CountAsync(d => d.Id == request.DoctorId && d.UserId == userId) == 1)
            {
                return true;
            }
        }

        return tenantId == null && await _permissionChecker.IsGrantedAsync(
            new UserIdentifier(null, userId), PermissionNames.Platform_Payments_Confirm);
    }
}
