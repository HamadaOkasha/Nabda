using Abp;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Nabda.Authorization;
using Nabda.Files;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>
/// A doctor's current photo: the doctor and a licence reviewer. Public pages get their own endpoint in phase 8.
/// </summary>
public class DoctorProfileImageFileAccessPolicy : IFileAccessPolicy
{
    private readonly IRepository<Doctor> _doctors;
    private readonly IPermissionChecker _permissionChecker;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public DoctorProfileImageFileAccessPolicy(
        IRepository<Doctor> doctors,
        IPermissionChecker permissionChecker,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _doctors = doctors;
        _permissionChecker = permissionChecker;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public FileCategory Category => FileCategory.ProfileImage;

    public async Task<bool> CanReadAsync(StoredFile file, long userId, int? tenantId)
    {
        Doctor doctor;
        using (_unitOfWorkManager.Current.SetTenantId(null))
        {
            doctor = await _doctors.FirstOrDefaultAsync(d => d.ProfileImageId == file.Id);
        }

        if (doctor == null)
        {
            return false;
        }

        return doctor.UserId == userId ||
               (tenantId == null && await _permissionChecker.IsGrantedAsync(
                   new UserIdentifier(null, userId), PermissionNames.Platform_Doctors_ReviewLicense));
    }
}
