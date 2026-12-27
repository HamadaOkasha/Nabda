using Abp;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Files;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>
/// A doctor's documents: the doctor, a licence reviewer once the application has been sent, and after payment the
/// Doctor account of that doctor's clinic. Never a receptionist.
/// </summary>
public class DoctorDocumentFileAccessPolicy : IFileAccessPolicy
{
    private readonly IRepository<DoctorDocument, long> _documents;
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<DoctorApplication> _applications;
    private readonly IPermissionChecker _permissionChecker;
    private readonly UserManager _userManager;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public DoctorDocumentFileAccessPolicy(
        IRepository<DoctorDocument, long> documents,
        IRepository<Doctor> doctors,
        IRepository<DoctorApplication> applications,
        IPermissionChecker permissionChecker,
        UserManager userManager,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _documents = documents;
        _doctors = doctors;
        _applications = applications;
        _permissionChecker = permissionChecker;
        _userManager = userManager;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public FileCategory Category => FileCategory.DoctorDocument;

    public async Task<bool> CanReadAsync(StoredFile file, long userId, int? tenantId)
    {
        Doctor doctor;
        bool sent;
        using (_unitOfWorkManager.Current.SetTenantId(null))
        {
            var document = await _documents.FirstOrDefaultAsync(d => d.FileId == file.Id);
            if (document == null)
            {
                return false;
            }

            doctor = await _doctors.FirstOrDefaultAsync(d => d.Id == document.DoctorId);
            sent = await _applications.FirstOrDefaultAsync(a =>
                a.DoctorId == document.DoctorId && a.Status != ApplicationStatus.Draft &&
                a.Status != ApplicationStatus.LicenseRejected) != null;
        }

        if (doctor == null)
        {
            return false;
        }

        if (doctor.UserId == userId)
        {
            return true;
        }

        if (tenantId == null)
        {
            return sent && await _permissionChecker.IsGrantedAsync(
                new UserIdentifier(null, userId), PermissionNames.Platform_Doctors_ReviewLicense);
        }

        return doctor.TenantId == tenantId &&
               (await _userManager.FindByIdAsync(userId.ToString()))?.UserType == UserType.Doctor;
    }
}
