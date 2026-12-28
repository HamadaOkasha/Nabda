using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Roles;
using Nabda.Roles.Dto;
using Nabda.Users;
using Nabda.Users.Dto;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Authorization;

/// <summary>Staff who manage users or roles, without being an administrator, cannot raise themselves or others.</summary>
public class StaffGrantGuard_Tests : NabdaTestBase
{
    private const string Held = PermissionNames.Platform_Geography;
    private const string NotHeld = PermissionNames.Platform_Payments_Confirm;

    private long _adminId;

    private IUserAppService Users => Resolve<IUserAppService>();

    private IRoleAppService Roles => Resolve<IRoleAppService>();

    public StaffGrantGuard_Tests()
    {
        LoginAsHostAdmin();
        _adminId = AbpSession.UserId.Value;
    }

    [Fact]
    public async Task Staff_Should_Not_Give_Or_Take_The_Admin_Role()
    {
        var staff = await ActAsStaffAsync();
        var other = await AddUserAsync("other");

        await RefusedAsync(() => Users.UpdateAsync(Dto(staff, "ADMIN")));
        await RefusedAsync(() => Users.UpdateAsync(Dto(other, "Admin")));
        await RefusedAsync(() => Users.CreateAsync(new CreateUserDto
        {
            UserName = "new", Name = "New", Surname = "User", EmailAddress = "new@example.com", IsActive = true,
            Password = TestAdminPassword, RoleNames = ["ADMIN"]
        }));

        (await UsingDbContextAsync(null, c => c.UserRoles.CountAsync(r => r.UserId == other.Id))).ShouldBe(0);
        (await UsingDbContextAsync(null, c => c.Users.CountAsync(u => u.UserName == "new"))).ShouldBe(0);
    }

    [Theory]
    [InlineData("Update")]
    [InlineData("Delete")]
    [InlineData("Activate")]
    [InlineData("DeActivate")]
    [InlineData("Unlock")]
    public async Task Staff_Should_Not_Change_An_Admin_Account(string action)
    {
        await ActAsStaffAsync();
        var admin = await UsingDbContextAsync(null, c => c.Users.AsNoTracking().SingleAsync(u => u.Id == _adminId));
        var input = new EntityDto<long>(_adminId);

        await RefusedAsync(action switch
        {
            "Update" => () => Users.UpdateAsync(Dto(admin, "ADMIN")),
            "Delete" => () => Users.DeleteAsync(input),
            "Activate" => () => Users.Activate(input),
            "DeActivate" => () => Users.DeActivate(input),
            _ => () => Users.Unlock(new UnlockUserDto { UserId = _adminId })
        });
    }

    [Fact]
    public async Task Staff_Should_Give_And_Take_Only_Roles_Within_Their_Permissions()
    {
        await AddRoleAsync("Small", Held);
        await AddRoleAsync("Big", Held, NotHeld);
        var big = await AddUserAsync("big", "Big");
        var other = await AddUserAsync("other");
        await ActAsStaffAsync();

        await Users.UpdateAsync(Dto(other, "SMALL"));
        await RefusedAsync(() => Users.UpdateAsync(Dto(other, "SMALL", "BIG")));
        await RefusedAsync(() => Users.UpdateAsync(Dto(big)));

        // A role that stays does not matter
        big.Name = "Changed";
        await Users.UpdateAsync(Dto(big, "BIG", "SMALL"));
    }

    [Fact]
    public async Task Changing_IsActive_Should_Need_The_Activation_Permission()
    {
        var other = await AddUserAsync("other");
        await ActAsStaffAsync(mayActivate: false);

        other.Name = "Changed";
        await Users.UpdateAsync(Dto(other));
        other.IsActive = false;
        await RefusedAsync(() => Users.UpdateAsync(Dto(other)));
    }

    [Fact]
    public async Task Staff_Should_Change_Only_Permissions_They_Hold()
    {
        var small = await AddRoleAsync("Small", Held);
        var big = await AddRoleAsync("Big", NotHeld);
        var admin = await UsingDbContextAsync(null, c =>
            c.Roles.AsNoTracking().SingleAsync(r => r.Name == StaticRoleNames.Host.Admin && r.TenantId == null));
        await ActAsStaffAsync();

        await RefusedAsync(() => Roles.CreateAsync(new CreateRoleDto
        {
            Name = "Mine", DisplayName = "Mine", GrantedPermissions = [NotHeld]
        }));
        await RefusedAsync(() => Roles.UpdateAsync(Dto(small, Held, NotHeld)));
        await RefusedAsync(() => Roles.UpdateAsync(Dto(big)));
        await RefusedAsync(() => Roles.DeleteAsync(new EntityDto(big.Id)));
        await RefusedAsync(() => Roles.UpdateAsync(Dto(admin, Held)));

        await Roles.UpdateAsync(Dto(big, NotHeld, Held));
        await Roles.UpdateAsync(Dto(small));
        await Roles.DeleteAsync(new EntityDto(small.Id));
    }

    [Fact]
    public async Task An_Admin_Should_Manage_Everything_But_One_Admin_Must_Remain()
    {
        var role = await AddRoleAsync("Role", Held);
        await Roles.UpdateAsync(Dto(role, Held, NotHeld));
        var admin = await UsingDbContextAsync(null, c => c.Users.AsNoTracking().SingleAsync(u => u.Id == _adminId));
        await Should.ThrowAsync<UserFriendlyException>(() => Users.UpdateAsync(Dto(admin)));
        await Should.ThrowAsync<UserFriendlyException>(() => Users.DeActivate(new EntityDto<long>(_adminId)));

        var second = await AddUserAsync("second", StaticRoleNames.Host.Admin);
        await Users.DeActivate(new EntityDto<long>(second.Id));
        await Should.ThrowAsync<UserFriendlyException>(() => Users.DeActivate(new EntityDto<long>(_adminId)));
    }

    private static async Task RefusedAsync(Func<Task> work)
    {
        await Should.ThrowAsync<AbpAuthorizationException>(work);
    }

    private async Task<User> ActAsStaffAsync(bool mayActivate = true)
    {
        var permissions = new List<string> { PermissionNames.Pages_Users, PermissionNames.Pages_Roles, Held };
        if (mayActivate)
        {
            permissions.Add(PermissionNames.Pages_Users_Activation);
        }

        await AddRoleAsync("Managers", permissions.ToArray());
        var staff = await AddUserAsync("staff", "Managers");
        AbpSession.UserId = staff.Id;
        return staff;
    }

    private async Task<Role> AddRoleAsync(string name, params string[] permissions)
    {
        var dto = await Roles.CreateAsync(new CreateRoleDto
        {
            Name = name, DisplayName = name, GrantedPermissions = permissions.ToList()
        });
        return await UsingDbContextAsync(null, c => c.Roles.AsNoTracking().SingleAsync(r => r.Id == dto.Id));
    }

    private async Task<User> AddUserAsync(string name, params string[] roles)
    {
        var admin = AbpSession.UserId;
        AbpSession.UserId = _adminId;
        var dto = await Users.CreateAsync(new CreateUserDto
        {
            UserName = name, Name = name, Surname = "Test", EmailAddress = name + "@example.com", IsActive = true,
            Password = TestAdminPassword, RoleNames = roles
        });
        AbpSession.UserId = admin;
        return await UsingDbContextAsync(null, c => c.Users.AsNoTracking().SingleAsync(u => u.Id == dto.Id));
    }

    private static UserDto Dto(User user, params string[] roles)
    {
        return new UserDto
        {
            Id = user.Id, UserName = user.UserName, Name = user.Name, Surname = user.Surname,
            EmailAddress = user.EmailAddress, IsActive = user.IsActive, RoleNames = roles
        };
    }

    private static RoleDto Dto(Role role, params string[] permissions)
    {
        return new RoleDto
        {
            Id = role.Id, Name = role.Name, DisplayName = role.DisplayName, GrantedPermissions = permissions.ToList()
        };
    }
}
