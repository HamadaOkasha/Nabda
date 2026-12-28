using Abp.Authorization;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using Abp.UI;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Authorization;

/// <summary>
/// Keeps staff who manage users or roles from raising themselves: they give and take only what they hold, and only an
/// administrator touches administrators. The callers check their own permission first.
/// </summary>
public class StaffGrantGuard : DomainService
{
    private readonly UserManager _userManager;
    private readonly RoleManager _roleManager;
    private readonly IPermissionChecker _permissionChecker;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public StaffGrantGuard(UserManager userManager, RoleManager roleManager, IPermissionChecker permissionChecker)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _permissionChecker = permissionChecker;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public async Task<bool> IsAdminAsync()
    {
        return AbpSession.TenantId == null
            && AbpSession.UserId != null
            && await IsAdminAsync(await _userManager.GetUserByIdAsync(AbpSession.UserId.Value));
    }

    /// <summary>Before any change of an account. An administrator may be changed only by another one.</summary>
    public async Task CheckAccountAsync(User account)
    {
        if (await IsAdminAsync(account) && !await IsAdminAsync())
        {
            throw Refuse();
        }
    }

    /// <summary>Before an account is deactivated or deleted, or loses roles: one active administrator must remain.</summary>
    public async Task CheckNotLastAdminAsync(User account)
    {
        if (await IsAdminAsync(account) &&
            !(await _userManager.GetUsersInRoleAsync(StaticRoleNames.Host.Admin)).Any(u => u.Id != account.Id && u.IsActive))
        {
            throw new UserFriendlyException(L("LastAdminMustRemain"));
        }
    }

    /// <param name="roleNames">The roles that the account will have. Those it keeps are not checked.</param>
    public async Task CheckRolesAsync(User account, IEnumerable<string> roleNames)
    {
        var after = roleNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var before = account == null
            ? new HashSet<string>()
            : (await _userManager.GetRolesAsync(account)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (before.Contains(StaticRoleNames.Host.Admin) && !after.Contains(StaticRoleNames.Host.Admin))
        {
            await CheckNotLastAdminAsync(account);
        }

        after.SymmetricExceptWith(before);
        if (after.Count == 0 || await IsAdminAsync())
        {
            return;
        }

        foreach (var name in after)
        {
            var role = await _roleManager.GetRoleByNameAsync(name);
            if (IsAdminRole(role))
            {
                throw Refuse();
            }

            await CheckHeldAsync((await _roleManager.GetGrantedPermissionsAsync(role)).Select(p => p.Name));
        }
    }

    /// <param name="role">Null for a new role.</param>
    /// <param name="permissions">The permissions that the role will have, none when it is deleted.</param>
    public async Task CheckRoleAsync(Role role, IEnumerable<string> permissions)
    {
        if (await IsAdminAsync())
        {
            return;
        }

        if (role != null && IsAdminRole(role))
        {
            throw Refuse();
        }

        var changed = permissions.ToHashSet();
        if (role != null)
        {
            changed.SymmetricExceptWith((await _roleManager.GetGrantedPermissionsAsync(role)).Select(p => p.Name));
        }

        await CheckHeldAsync(changed);
    }

    private async Task CheckHeldAsync(IEnumerable<string> permissions)
    {
        foreach (var permission in permissions)
        {
            if (!await _permissionChecker.IsGrantedAsync(permission))
            {
                throw Refuse();
            }
        }
    }

    private async Task<bool> IsAdminAsync(User account)
    {
        return account.TenantId == null && await _userManager.IsInRoleAsync(account, StaticRoleNames.Host.Admin);
    }

    private static bool IsAdminRole(Role role)
    {
        return role.TenantId == null && role.IsStatic &&
            string.Equals(role.Name, StaticRoleNames.Host.Admin, StringComparison.OrdinalIgnoreCase);
    }

    private AbpAuthorizationException Refuse()
    {
        return new AbpAuthorizationException(L("StaffGrantDenied"));
    }
}
