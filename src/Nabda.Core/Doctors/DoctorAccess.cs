using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using Abp.UI;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Data;
using Nabda.Locking;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>
/// Decides who may use a method of the clinic setup (branches, services and the schedule), and whose data it works on.
/// Call <see cref="CheckForChangeAsync"/> in every such method that changes data, <see cref="CheckForWorkAsync"/>
/// in every one that changes appointments, payments or the queue, and <see cref="CheckAsync"/> in
/// every one that only reads. Take <see cref="IHasOwnerDoctor.OwnerDoctorId"/> of new rows from the result, never from
/// the request. Set their TenantId too, from the current tenant, and that of a link from its parent: ABP fills it by
/// itself only for <c>IMustHaveTenant</c>.
/// A user who has been disabled is refused at once, although their token still stands: the permission check of
/// <see cref="UserManager"/> refuses them, and so does this class for a doctor who has no permissions.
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
    private readonly IAppLock _appLock;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public DoctorAccess(
        IRepository<Doctor> doctors,
        IRepository<User, long> users,
        ICurrentDoctor currentDoctor,
        IPermissionChecker permissionChecker,
        IAppLock appLock)
    {
        _appLock = appLock;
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

    /// <summary>
    /// <see cref="CheckAsync"/> for the daily work that changes something: appointments, payments and the queue. A
    /// suspended clinic only reads. It takes no lock, as the reception works at the same time.
    /// </summary>
    public async Task<int> CheckForWorkAsync(string permission)
    {
        var doctorId = await CheckAsync(permission);
        if (!await IsOpenForWorkAsync(doctorId))
        {
            throw new UserFriendlyException(L("ClinicSuspended"));
        }

        return doctorId;
    }

    /// <summary>False for a suspended clinic, which only reads.</summary>
    public async Task<bool> IsOpenForWorkAsync(int doctorId)
    {
        return await _doctors.CountAsync(d => d.Id == doctorId && d.AccountStatus == AccountStatus.Active) > 0;
    }

    /// <summary>
    /// <see cref="CheckAsync"/> for a method that changes the setup (branches, services or the schedule). It also takes
    /// the doctor's lock exclusively until the transaction ends, so call it before reading anything that the change
    /// depends on. Under the lock it checks that the caller still works on the same side of the payment, and that both the
    /// doctor's account and the user are active. A rejected licence does not matter here.
    /// </summary>
    public async Task<int> CheckForChangeAsync(string permission)
    {
        var doctorId = await CheckAsync(permission);
        try
        {
            await _appLock.AcquireAsync(AppLockNames.Doctor(doctorId));
        }
        catch (TimeoutException)
        {
            throw new UserFriendlyException(L("PleaseTryAgain"));
        }

        // The doctor may have paid while this request waited: its rows would belong to nobody.
        var tenantId = AbpSession.TenantId;
        var mayChange = await _doctors.CountAsync(d =>
                d.Id == doctorId && d.TenantId == tenantId && d.AccountStatus == AccountStatus.Active) > 0
            && await IsActiveUserAsync(AbpSession.UserId.Value);
        if (!mayChange)
        {
            throw new AbpAuthorizationException(L("ClinicSetupAccessDenied"));
        }

        return doctorId;
    }

    // A count asks the database, whatever has been read before
    private async Task<bool> IsActiveUserAsync(long userId)
    {
        return await _users.CountAsync(u => u.Id == userId && u.IsActive) > 0;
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
        var user = doctorId == null ? null : await _users.FirstOrDefaultAsync(userId);
        if (user?.UserType != UserType.Applicant || !user.IsActive)
        {
            return null;
        }

        // A doctor who has paid since signing in must sign in again: their data belongs to the clinic now.
        return (await _doctors.FirstOrDefaultAsync(d => d.Id == doctorId && d.UserId == userId && d.TenantId == null))?.Id;
    }
}
