using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Data;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>
/// Decides who may use a method of the clinic setup (branches, services and the schedule), and whose data it works on.
/// Call it in every such method and take <see cref="IHasOwnerDoctor.OwnerDoctorId"/> of new rows from the result,
/// never from the request.
/// </summary>
public class DoctorAccess : DomainService
{
    // A doctor who has not paid has no roles, so no permissions: these say which methods are theirs.
    private static readonly string[] ForApplicants =
    {
        PermissionNames.Clinic_Branches,
        PermissionNames.Clinic_Services,
        PermissionNames.Clinic_Schedule
    };

    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<User, long> _users;
    private readonly ICurrentDoctor _currentDoctor;
    private readonly IPermissionChecker _permissionChecker;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public DoctorAccess(
        IRepository<Doctor> doctors,
        IRepository<User, long> users,
        ICurrentDoctor currentDoctor,
        IPermissionChecker permissionChecker)
    {
        _doctors = doctors;
        _users = users;
        _currentDoctor = currentDoctor;
        _permissionChecker = permissionChecker;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// Allows a clinic user who has any of the permissions, and a doctor who has not paid yet if one of them is for
    /// branches, services or the schedule.
    /// </summary>
    /// <returns>The ID of the doctor whose data the caller works on.</returns>
    /// <exception cref="AbpAuthorizationException">Everyone else.</exception>
    public async Task<int> CheckAsync(params string[] anyOfPermissions)
    {
        var userId = AbpSession.UserId;
        var tenantId = AbpSession.TenantId;

        int? doctorId = null;
        if (userId != null && tenantId != null)
        {
            if (await IsGrantedAnyAsync(anyOfPermissions))
            {
                doctorId = (await _doctors.FirstOrDefaultAsync(d => d.TenantId == tenantId))?.Id;
            }
        }
        else if (userId != null && anyOfPermissions.Intersect(ForApplicants).Any())
        {
            doctorId = await GetApplicantDoctorIdAsync(userId.Value);
        }

        return doctorId ?? throw new AbpAuthorizationException(L("ClinicSetupAccessDenied"));
    }

    private async Task<bool> IsGrantedAnyAsync(string[] permissions)
    {
        foreach (var permission in permissions)
        {
            if (await _permissionChecker.IsGrantedAsync(permission))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<int?> GetApplicantDoctorIdAsync(long userId)
    {
        var doctorId = _currentDoctor.DoctorId;
        if (doctorId == null || (await _users.FirstOrDefaultAsync(userId))?.UserType != UserType.Applicant)
        {
            return null;
        }

        // A doctor who has paid since signing in must sign in again: their data belongs to the clinic now.
        return (await _doctors.FirstOrDefaultAsync(d => d.Id == doctorId && d.UserId == userId && d.TenantId == null))?.Id;
    }
}
