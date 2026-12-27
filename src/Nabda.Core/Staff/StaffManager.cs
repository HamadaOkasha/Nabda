using Abp.Application.Features;
using Abp.Authorization;
using Abp.Authorization.Users;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.IdentityFramework;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Features;
using Nabda.Locking;
using Nabda.Validation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Staff;

/// <summary>
/// The receptionists of the current clinic. The caller has checked the permission, and for a change holds the doctor's
/// lock, so that the limit of the plan cannot be passed by two requests together.
/// </summary>
public class StaffManager : DomainService
{
    private readonly IRepository<User, long> _users;
    private readonly UserManager _userManager;
    private readonly RefreshTokenManager _refreshTokenManager;
    private readonly IPermissionManager _permissionManager;
    private readonly IFeatureChecker _featureChecker;
    private readonly IAppLock _appLock;

    public StaffManager(
        IRepository<User, long> users,
        UserManager userManager,
        RefreshTokenManager refreshTokenManager,
        IPermissionManager permissionManager,
        IFeatureChecker featureChecker,
        IAppLock appLock)
    {
        _users = users;
        _userManager = userManager;
        _refreshTokenManager = refreshTokenManager;
        _permissionManager = permissionManager;
        _featureChecker = featureChecker;
        _appLock = appLock;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public Task<List<User>> GetAllAsync()
    {
        var tenantId = CurrentTenantId;

        return _users.GetAll()
            .Where(u => u.TenantId == tenantId && u.UserType == UserType.Receptionist)
            .OrderBy(u => u.Id)
            .ToListAsync();
    }

    /// <summary>Only a receptionist of this clinic: never the doctor, and nobody of another clinic.</summary>
    public async Task<User> GetAsync(long id)
    {
        var tenantId = CurrentTenantId;

        return await _users.FirstOrDefaultAsync(u =>
                   u.Id == id && u.TenantId == tenantId && u.UserType == UserType.Receptionist)
               ?? throw new EntityNotFoundException(typeof(User), id);
    }

    public async Task<List<string>> GetPermissionsAsync(User user)
    {
        var granted = (await _userManager.GetGrantedPermissionsAsync(user)).Select(p => p.Name).ToHashSet();

        return StaffPermissions.Grantable.Where(granted.Contains).ToList();
    }

    public async Task<User> CreateAsync(string name, string phoneNumber, string password)
    {
        if (!PhoneNumbers.TryNormalize(phoneNumber, out var phone))
        {
            throw new UserFriendlyException(L("InvalidPhoneNumber"));
        }

        var tenantId = CurrentTenantId;
        // Two accounts of one clinic with one phone could not be told apart when signing in
        if (await _users.GetAll().Where(PasswordLoginManager.PortalAccounts(phone)).AnyAsync(u => u.TenantId == tenantId))
        {
            throw new UserFriendlyException(L("StaffPhoneTaken"));
        }

        await CheckLimitAsync();

        var userName = "r." + phone.TrimStart('+');
        var user = new User
        {
            TenantId = tenantId,
            UserType = UserType.Receptionist,
            UserName = userName,
            PhoneNumber = phone,
            // ABP needs a unique address
            EmailAddress = userName + "@accounts.nabda.invalid",
            Roles = new List<UserRole>()
        };
        SetName(user, name);
        user.SetNormalizedNames();

        await _userManager.InitializeOptionsAsync(tenantId);
        (await _userManager.CreateAsync(user, password)).CheckErrors(LocalizationManager);
        await CurrentUnitOfWork.SaveChangesAsync(); // Gives the ID
        (await _userManager.AddToRoleAsync(user, StaticRoleNames.Tenants.Receptionist)).CheckErrors(LocalizationManager);

        return user;
    }

    public void SetName(User user, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > AbpUserBase.MaxNameLength)
        {
            throw new UserFriendlyException(L("StaffNameInvalid", AbpUserBase.MaxNameLength));
        }

        // One field on the screen. ABP needs both.
        user.Name = name.Trim();
        user.Surname = "-";
    }

    /// <summary>Gives exactly these, and takes away the rest.</summary>
    public async Task SetPermissionsAsync(User user, IReadOnlyCollection<string> permissions)
    {
        if (permissions.Except(StaffPermissions.Grantable).Any())
        {
            throw new UserFriendlyException(L("StaffPermissionNotAllowed"));
        }

        foreach (var name in StaffPermissions.Grantable)
        {
            var permission = _permissionManager.GetPermission(name);
            if (permissions.Contains(name))
            {
                await _userManager.GrantPermissionAsync(user, permission);
            }
            else
            {
                await _userManager.ProhibitPermissionAsync(user, permission);
            }
        }
    }

    /// <summary>For a receptionist who forgot it. Ends their sessions.</summary>
    public async Task SetPasswordAsync(User user, string password)
    {
        await _refreshTokenManager.RevokeAllForUserAsync(user.Id, RefreshTokenRevokeReason.PasswordChanged);
        await _userManager.InitializeOptionsAsync(user.TenantId);
        (await _userManager.ChangePasswordAsync(user, password)).CheckErrors(LocalizationManager);
        await EndLockoutAsync(user);
    }

    public async Task ActivateAsync(User user)
    {
        if (!user.IsActive)
        {
            await CheckLimitAsync();
            user.IsActive = true;
        }
    }

    /// <summary>Refuses the receptionist at once, although their token still stands.</summary>
    public async Task DeactivateAsync(User user)
    {
        await _refreshTokenManager.RevokeAllForUserAsync(user.Id, RefreshTokenRevokeReason.UserInactive);
        user.IsActive = false;
    }

    public async Task DeleteAsync(User user)
    {
        await DeactivateAsync(user);
        await _userManager.DeleteAsync(user);
    }

    /// <summary>After too many wrong passwords.</summary>
    public async Task EndLockoutAsync(User user)
    {
        await _appLock.AcquireAsync(PasswordLoginManager.GetAccountLockName(user.Id));
        user.AccessFailedCount = 0;
        user.LockoutEndDateUtc = null;
    }

    private int CurrentTenantId =>
        CurrentUnitOfWork.GetTenantId() ?? throw new InvalidOperationException("Only a clinic has receptionists.");

    private async Task CheckLimitAsync()
    {
        var tenantId = CurrentTenantId;
        var max = int.Parse(await _featureChecker.GetValueAsync(tenantId, NabdaFeatures.MaxReceptionists));
        if (await _users.CountAsync(u =>
                u.TenantId == tenantId && u.UserType == UserType.Receptionist && u.IsActive) >= max)
        {
            throw new UserFriendlyException(L("StaffLimitReached", max));
        }
    }
}
