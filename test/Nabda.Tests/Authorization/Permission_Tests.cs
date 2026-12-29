using Abp.Authorization;
using Abp.Authorization.Roles;
using Abp.Authorization.Users;
using Abp.Domain.Uow;
using Abp.Localization;
using Abp.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Authorization.Roles;
using Nabda.EntityFrameworkCore.Seed;
using Nabda.MultiTenancy;
using Nabda.MultiTenancy.Dto;
using Shouldly;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Authorization;

public class Permission_Tests : NabdaTestBase
{
    // Development Plan section 3. A new permission must be added here, on the side it belongs to.
    private static readonly string[] Platform =
    {
        "Platform.Dashboard", "Platform.Doctors", "Platform.Doctors.ReviewLicense", "Platform.Doctors.Approve",
        "Platform.Doctors.Hide", "Platform.Tenants", "Platform.Plans", "Platform.Payments", "Platform.Payments.Confirm",
        "Platform.Refunds", "Platform.Specialties", "Platform.Geography", "Platform.Reports", "Platform.AuditLogs",
        "Platform.Settings", "Platform.NotificationTemplates", "Platform.Monitoring", "Platform.Privacy"
    };

    private static readonly string[] DoctorOnly =
    {
        "Clinic.Settings", "Clinic.Branches", "Clinic.Services", "Clinic.Schedule", "Clinic.Staff",
        "Clinic.Subscription", "Clinic.Reports", "Clinic.Devices", "Clinic.Payments.Refund", "Clinic.Medical.Edit"
    };

    private static readonly string[] Receptionist =
    {
        "Clinic.Appointments.View", "Clinic.Appointments.Create", "Clinic.Appointments.Edit",
        "Clinic.Appointments.Confirm", "Clinic.Appointments.Cancel", "Clinic.Patients.View",
        "Clinic.Payments.View", "Clinic.Payments.Verify", "Clinic.Queue", "Clinic.Patients.Edit", "Clinic.Medical.View"
    };

    private static readonly string[] TemplateScreens =
    {
        "Pages.Users", "Pages.Users.Activation", "Pages.Roles", "Pages.Tenants"
    };

    private static readonly string[] Clinic = DoctorOnly.Concat(Receptionist).ToArray();

    private static readonly string[] HostSide = Platform.Concat(TemplateScreens).ToArray();

    private static List<string> Constants()
    {
        return typeof(PermissionNames)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue())
            .ToList();
    }

    private static List<Permission> Registered()
    {
        return PermissionFinder.GetAllPermissions(new NabdaAuthorizationProvider()).ToList();
    }

    [Fact]
    public void Every_Constant_Should_Be_Registered_And_Nothing_Else()
    {
        Constants().ShouldBe(HostSide.Concat(Clinic), ignoreOrder: true);
        Registered().Select(p => p.Name).ShouldBe(Constants(), ignoreOrder: true);
    }

    [Fact]
    public void Every_Permission_Should_Have_The_Right_Side()
    {
        foreach (var permission in Registered())
        {
            var expected = Clinic.Contains(permission.Name) ? MultiTenancySides.Tenant : MultiTenancySides.Host;
            permission.MultiTenancySides.ShouldBe(expected, permission.Name);
        }
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Every_Permission_Should_Have_A_Text(string culture)
    {
        var source = Resolve<ILocalizationManager>().GetSource(NabdaConsts.LocalizationSourceName);

        Registered()
            .Select(p => ((LocalizableString)p.DisplayName).Name)
            .Where(name => string.IsNullOrWhiteSpace(
                source.GetStringOrNull(name, CultureInfo.GetCultureInfo(culture), tryDefaults: false)))
            .ShouldBeEmpty();
    }

    [Fact]
    public void Receptionist_List_Should_Match_The_Plan()
    {
        ClinicPermissions.ForReceptionists.ShouldBe(Receptionist, ignoreOrder: true);
    }

    [Fact]
    public async Task Doctor_Should_Have_Exactly_The_Clinic_Permissions()
    {
        // The default tenant's admin is its doctor.
        (await GrantedToCurrentUserAsync()).ShouldBe(Clinic, ignoreOrder: true);

        // Nothing is stored, so existing clinics get new permissions without seeding.
        (await UsingDbContextAsync(context => context.Permissions.IgnoreQueryFilters().CountAsync(p => p.TenantId != null)))
            .ShouldBe(0);
    }

    [Fact]
    public async Task Receptionist_Should_Start_With_No_Permissions()
    {
        await CreateTenantUserAsync("reception", StaticRoleNames.Tenants.Receptionist);
        LoginAsTenant("Default", "reception");

        (await GrantedToCurrentUserAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Platform_Permissions_Should_Not_Work_On_The_Tenant_Side()
    {
        var user = await CreateTenantUserAsync("reception", StaticRoleNames.Tenants.Receptionist);
        var roleId = UsingDbContext(context => context.Roles.Single(r => r.TenantId == 1 && r.Name == StaticRoleNames.Tenants.Receptionist).Id);

        // Grant every host permission, both to the role and to the user directly.
        await UsingDbContextAsync(async context =>
        {
            foreach (var name in HostSide)
            {
                await context.Permissions.AddAsync(new RolePermissionSetting { TenantId = 1, RoleId = roleId, Name = name, IsGranted = true });
                await context.Permissions.AddAsync(new UserPermissionSetting { TenantId = 1, UserId = user.Id, Name = name, IsGranted = true });
            }
        });
        LoginAsTenant("Default", "reception");

        (await GrantedToCurrentUserAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Host_Admin_Should_Have_Exactly_The_Host_Permissions()
    {
        LoginAsHostAdmin();

        (await GrantedToCurrentUserAsync()).ShouldBe(HostSide, ignoreOrder: true);
    }

    [MultiTenantFact]
    public async Task First_User_Of_A_New_Clinic_Should_Be_Its_Doctor()
    {
        LoginAsHostAdmin();
        var tenant = await Resolve<ITenantAppService>().CreateAsync(new CreateTenantDto
        {
            TenancyName = "acme",
            Name = "Acme",
            AdminEmailAddress = "admin@acme.test",
            AdminPhoneNumber = "01012345678",
            AdminPassword = "Acme-Passw0rd",
            IsActive = true
        });

        LoginAsTenant("acme", "admin");

        (await GrantedToCurrentUserAsync()).ShouldBe(Clinic, ignoreOrder: true);
        (await UsingDbContextAsync(context => context.Roles.Where(r => r.TenantId == tenant.Id).Select(r => r.Name).ToListAsync()))
            .ShouldBe(new[] { StaticRoleNames.Tenants.Doctor, StaticRoleNames.Tenants.Receptionist }, ignoreOrder: true);
    }

    [Fact]
    public async Task Seeding_Should_Turn_The_Former_Admin_Role_Into_Doctor()
    {
        // As seeded before: a static Admin role per tenant, with stored grants, and no clinic roles.
        await UsingDbContextAsync(null, async context =>
        {
            var roles = await context.Roles.IgnoreQueryFilters().Where(r => r.TenantId == 1).ToListAsync();
            var former = roles.Single(r => r.Name == StaticRoleNames.Tenants.Doctor);
            former.Name = former.DisplayName = "Admin";
            former.SetNormalizedName();
            context.Roles.Remove(roles.Single(r => r.Name == StaticRoleNames.Tenants.Receptionist));
            context.Permissions.Add(new RolePermissionSetting { TenantId = 1, RoleId = former.Id, Name = "Pages.Users", IsGranted = true });

            var other = context.Tenants.Add(new Tenant("other", "Other")).Entity;
            await context.SaveChangesAsync();
            context.Roles.Add(new Nabda.Authorization.Roles.Role(other.Id, "Admin", "Admin") { IsStatic = true, NormalizedName = "ADMIN" });
        });

        await UsingDbContextAsync(null, context =>
        {
            SeedHelper.SeedHostDb(context, TestAdminPassword);
            return Task.CompletedTask;
        });

        (await GrantedToCurrentUserAsync()).ShouldBe(Clinic, ignoreOrder: true);
        await UsingDbContextAsync(null, async context =>
        {
            var roles = await context.Roles.IgnoreQueryFilters().Where(r => r.TenantId != null && !r.IsDeleted).ToListAsync();
            roles.GroupBy(r => r.TenantId).Count().ShouldBe(2);
            foreach (var tenantRoles in roles.GroupBy(r => r.TenantId))
            {
                tenantRoles.Select(r => r.NormalizedName).ShouldBe(new[] { "DOCTOR", "RECEPTIONIST" }, ignoreOrder: true);
            }
        });
    }

    private async Task<List<string>> GrantedToCurrentUserAsync()
    {
        var checker = Resolve<IPermissionChecker>();
        var unitOfWorkManager = Resolve<IUnitOfWorkManager>();

        using var unitOfWork = unitOfWorkManager.Begin();
        using var tenant = unitOfWorkManager.Current.SetTenantId(AbpSession.TenantId);

        var granted = new List<string>();
        foreach (var name in Constants())
        {
            if (await checker.IsGrantedAsync(name))
            {
                granted.Add(name);
            }
        }

        await unitOfWork.CompleteAsync();
        return granted;
    }
}
