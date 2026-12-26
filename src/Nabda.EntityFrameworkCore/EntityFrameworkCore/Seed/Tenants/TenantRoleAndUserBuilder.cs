using Abp.Authorization.Users;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Microsoft.EntityFrameworkCore;
using System.Linq;

namespace Nabda.EntityFrameworkCore.Seed.Tenants;

public class TenantRoleAndUserBuilder
{
    private readonly NabdaDbContext _context;
    private readonly string _initialAdminPassword;
    private readonly int _tenantId;

    public TenantRoleAndUserBuilder(NabdaDbContext context, int tenantId, string initialAdminPassword)
    {
        _context = context;
        _tenantId = tenantId;
        _initialAdminPassword = initialAdminPassword;
    }

    public void Create()
    {
        CreateRolesAndUsers();
    }

    private void CreateRolesAndUsers()
    {
        new TenantRolesBuilder(_context, _tenantId).Create();

        var doctorRole = _context.Roles.IgnoreQueryFilters()
            .First(r => r.TenantId == _tenantId && r.Name == StaticRoleNames.Tenants.Doctor && !r.IsDeleted);

        // Admin user

        var adminUser = _context.Users.IgnoreQueryFilters().FirstOrDefault(u => u.TenantId == _tenantId && u.UserName == AbpUserBase.AdminUserName);
        if (adminUser == null)
        {
            adminUser = User.CreateTenantAdminUser(_tenantId, "admin@defaulttenant.com");
            adminUser.Password = InitialAdminPassword.Hash(adminUser, _initialAdminPassword);
            adminUser.IsLockoutEnabled = true;
            adminUser.IsEmailConfirmed = true;
            adminUser.IsActive = true;

            _context.Users.Add(adminUser);
            _context.SaveChanges();

            // Assign Doctor role to admin user
            _context.UserRoles.Add(new UserRole(_tenantId, adminUser.Id, doctorRole.Id));
            _context.SaveChanges();
        }
    }
}
