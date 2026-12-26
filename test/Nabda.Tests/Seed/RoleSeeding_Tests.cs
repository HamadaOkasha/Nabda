using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Roles;
using Nabda.EntityFrameworkCore.Seed;
using Nabda.Users;
using Nabda.Users.Dto;
using Shouldly;
using System;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Seed;

public class RoleSeeding_Tests : NabdaTestBase
{
    [Fact]
    public async Task The_Host_Admin_Role_Should_Not_Be_Given_To_New_Users()
    {
        LoginAsHostAdmin();

        var created = await Resolve<IUserAppService>().CreateAsync(new CreateUserDto
        {
            EmailAddress = "staff@example.com",
            IsActive = true,
            Name = "New",
            Surname = "Staff",
            Password = TestAdminPassword,
            UserName = "new.staff"
        });

        created.RoleNames.ShouldBeEmpty();
        (await HostAdminRoleAsync()).IsDefault.ShouldBeFalse();
    }

    [Fact]
    public async Task Seeding_Should_Correct_A_Host_Admin_Role_That_Is_Default()
    {
        await UsingDbContextAsync(null, async context =>
            (await context.Roles.IgnoreQueryFilters().SingleAsync(r => r.TenantId == null)).IsDefault = true);

        await SeedAsync();

        (await HostAdminRoleAsync()).IsDefault.ShouldBeFalse();
    }

    [Fact]
    public async Task Seeding_Should_Stop_At_A_Clinics_Own_Doctor_Role()
    {
        await UsingDbContextAsync(null, async context =>
        {
            var doctor = await context.Roles.IgnoreQueryFilters()
                .SingleAsync(r => r.TenantId == 1 && r.Name == StaticRoleNames.Tenants.Doctor);
            doctor.IsStatic = false;
        });

        var exception = await Should.ThrowAsync<InvalidOperationException>(SeedAsync);

        exception.Message.ShouldContain("Tenant 1 has its own role named \"Doctor\"");
    }

    private Task<Role> HostAdminRoleAsync()
    {
        return UsingDbContextAsync(null, context => context.Roles.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(r => r.TenantId == null && r.Name == StaticRoleNames.Host.Admin));
    }

    private Task SeedAsync()
    {
        return UsingDbContextAsync(null, context =>
        {
            SeedHelper.SeedHostDb(context, TestAdminPassword);
            return Task.CompletedTask;
        });
    }
}
