using Abp.Authorization;
using Abp.MultiTenancy;
using Abp.Zero.Configuration;
using System.Linq;

namespace Nabda.Authorization.Roles;

public static class AppRoleConfig
{
    public static void Configure(IRoleManagementConfig roleManagementConfig)
    {
        // Static host roles

        roleManagementConfig.StaticRoles.Add(
            new StaticRoleDefinition(
                StaticRoleNames.Host.Admin,
                MultiTenancySides.Host
            )
        );

        // Static tenant roles

        var doctor = new StaticRoleDefinition(
            StaticRoleNames.Tenants.Doctor,
            MultiTenancySides.Tenant
        );

        // Every clinic permission, taken from the provider so that a new one needs no change here or seeding.
        foreach (var permission in PermissionFinder.GetAllPermissions(new NabdaAuthorizationProvider())
                     .Where(p => p.MultiTenancySides == MultiTenancySides.Tenant))
        {
            doctor.GrantedPermissions.Add(permission.Name);
        }

        roleManagementConfig.StaticRoles.Add(doctor);

        roleManagementConfig.StaticRoles.Add(
            new StaticRoleDefinition(
                StaticRoleNames.Tenants.Receptionist,
                MultiTenancySides.Tenant
            )
        );
    }
}
