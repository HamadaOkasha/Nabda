using Nabda.Authorization.Roles;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;

namespace Nabda.EntityFrameworkCore.Seed.Tenants;

/// <summary>
/// Creates the clinic roles of a tenant. Their permissions come from AppRoleConfig, so none are stored here.
/// </summary>
public class TenantRolesBuilder
{
    // Tenants seeded before the clinic roles existed have this role, held by their first user.
    private const string FormerDoctorRoleName = "Admin";

    private readonly NabdaDbContext _context;
    private readonly int _tenantId;

    public TenantRolesBuilder(NabdaDbContext context, int tenantId)
    {
        _context = context;
        _tenantId = tenantId;
    }

    public void Create()
    {
        RefuseOwnDoctorRole();
        RenameFormerDoctorRole();
        AddRoleIfNotExists(StaticRoleNames.Tenants.Doctor);
        AddRoleIfNotExists(StaticRoleNames.Tenants.Receptionist);
    }

    // Permissions follow the role name, so a clinic's own role of this name would silently get all of them
    private void RefuseOwnDoctorRole()
    {
        var role = FindRole(StaticRoleNames.Tenants.Doctor);
        if (role != null && !role.IsStatic)
        {
            throw new InvalidOperationException(
                $"Tenant {_tenantId} has its own role named \"{role.Name}\" (ID {role.Id}). " +
                "Rename or delete that role, then seed again.");
        }
    }

    private void RenameFormerDoctorRole()
    {
        var role = FindRole(FormerDoctorRoleName);
        if (role == null || !role.IsStatic || FindRole(StaticRoleNames.Tenants.Doctor) != null)
        {
            return;
        }

        role.Name = role.DisplayName = StaticRoleNames.Tenants.Doctor;
        role.SetNormalizedName();
        _context.SaveChanges();
    }

    private void AddRoleIfNotExists(string name)
    {
        if (FindRole(name) != null)
        {
            return;
        }

        var role = new Role(_tenantId, name, name) { IsStatic = true };
        role.SetNormalizedName();
        _context.Roles.Add(role);
        _context.SaveChanges();
    }

    private Role FindRole(string name)
    {
        return _context.Roles.IgnoreQueryFilters()
            .FirstOrDefault(r => r.TenantId == _tenantId && r.Name == name && !r.IsDeleted);
    }
}
