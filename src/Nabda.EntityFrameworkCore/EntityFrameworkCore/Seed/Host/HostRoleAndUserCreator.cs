using Abp.Authorization;
using Abp;
using Abp.Authorization.Roles;
using Abp.Authorization.Users;
using Abp.Logging;
using Abp.MultiTenancy;
using Nabda.Authorization;
using Microsoft.AspNetCore.Identity;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Validation;
using Microsoft.EntityFrameworkCore;
using System.Linq;

namespace Nabda.EntityFrameworkCore.Seed.Host;

public class HostRoleAndUserCreator
{
    private readonly NabdaDbContext _context;
    private readonly string _initialAdminPassword;

    private readonly string _initialAdminUserName;

    public HostRoleAndUserCreator(
        NabdaDbContext context, string initialAdminPassword, string initialAdminUserName = null)
    {
        _context = context;
        _initialAdminPassword = initialAdminPassword;
        _initialAdminUserName = initialAdminUserName?.Trim();
    }

    public void Create()
    {
        CreateHostRoleAndUsers();
    }

    private void CreateHostRoleAndUsers()
    {
        // Admin role for host

        var adminRoleForHost = _context.Roles.IgnoreQueryFilters().FirstOrDefault(r => r.TenantId == null && r.Name == StaticRoleNames.Host.Admin);
        if (adminRoleForHost == null)
        {
            adminRoleForHost = _context.Roles.Add(new Role(null, StaticRoleNames.Host.Admin, StaticRoleNames.Host.Admin) { IsStatic = true }).Entity;
            _context.SaveChanges();
        }
        else if (adminRoleForHost.IsDefault)
        {
            // Seeded as a default role before, which gave it to every new user without a tenant
            adminRoleForHost.IsDefault = false;
            _context.SaveChanges();
        }

        // Grant all permissions to admin role for host

        var grantedPermissions = _context.Permissions.IgnoreQueryFilters()
            .OfType<RolePermissionSetting>()
            .Where(p => p.TenantId == null && p.RoleId == adminRoleForHost.Id)
            .Select(p => p.Name)
            .ToList();

        var permissions = PermissionFinder
            .GetAllPermissions(new NabdaAuthorizationProvider())
            .Where(p => p.MultiTenancySides.HasFlag(MultiTenancySides.Host) &&
                        !grantedPermissions.Contains(p.Name))
            .ToList();

        if (permissions.Any())
        {
            _context.Permissions.AddRange(
                permissions.Select(permission => new RolePermissionSetting
                {
                    TenantId = null,
                    Name = permission.Name,
                    IsGranted = true,
                    RoleId = adminRoleForHost.Id
                })
            );
            _context.SaveChanges();
        }

        // Admin user for host

        // Only the first one: later the name in the configuration changes nothing, and adds no second admin.
        var hasPlatformStaff = _context.Users.IgnoreQueryFilters()
            .Any(u => u.TenantId == null && (u.UserType == UserType.PlatformStaff || u.UserName == AbpUserBase.AdminUserName));
        if (!hasPlatformStaff)
        {
            var user = new User
            {
                TenantId = null,
                UserType = UserType.PlatformStaff,
                UserName = GetAdminUserName(),
                Name = "admin",
                Surname = "admin",
                EmailAddress = "admin@nabda.local",
                IsEmailConfirmed = true,
                IsActive = true
            };

            user.Password = InitialAdminPassword.Hash(user, _initialAdminPassword);
            user.IsLockoutEnabled = true;
            user.SetNormalizedNames();

            var adminUserForHost = _context.Users.Add(user).Entity;
            _context.SaveChanges();

            // Assign Admin role to admin user
            _context.UserRoles.Add(new UserRole(null, adminUserForHost.Id, adminRoleForHost.Id));
            _context.SaveChanges();
        }
    }

    private string GetAdminUserName()
    {
        var key = NabdaConsts.InitialAdminUserNameKey;

        if (string.IsNullOrEmpty(_initialAdminUserName))
        {
            LogHelper.Logger.Warn(
                $"Configuration value '{key}' is not set, so the host admin is named '{AbpUserBase.AdminUserName}', " +
                "which anyone can guess.");
            return AbpUserBase.AdminUserName;
        }

        // A login that reads as a phone number is looked up among phone numbers, never among platform staff.
        if (_initialAdminUserName.Length > AbpUserBase.MaxUserNameLength ||
            PhoneNumbers.TryNormalize(_initialAdminUserName, out _) ||
            // Identity would refuse every later change of an account with another character
            _initialAdminUserName.Any(c => !new UserOptions().AllowedUserNameCharacters.Contains(c)))
        {
            throw new AbpInitializationException(
                $"Configuration value '{key}' is too long, a phone number, or has a character that user names cannot have.");
        }

        return _initialAdminUserName;
    }
}
