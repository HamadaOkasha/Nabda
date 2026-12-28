using Abp.Application.Services.Dto;
using Abp.Domain.Uow;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Nabda.MultiTenancy;
using Nabda.MultiTenancy.Dto;
using Nabda.Users;
using Nabda.Users.Dto;
using Shouldly;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Users;

/// <summary>Which application service calls end the sessions of a user or clinic, and the user types they set.</summary>
public class SessionRevocation_Tests : NabdaTestBase
{
    private const string NewPassword = "An0ther-test-Passw0rd";

    [Fact]
    public async Task Deactivating_Or_Deleting_A_User_Should_Revoke_Their_Sessions()
    {
        LoginAsHostAdmin(); // Users are managed by platform staff
        var users = Resolve<IUserAppService>();
        var deactivated = await CreateUserWithSessionAsync("deactivated");
        var updated = await CreateUserWithSessionAsync("updated");
        var deleted = await CreateUserWithSessionAsync("deleted");
        var untouched = await CreateUserWithSessionAsync("untouched");

        await users.DeActivate(new EntityDto<long>(deactivated.Id));
        var dto = await users.GetAsync(new EntityDto<long>(updated.Id));
        dto.IsActive = false;
        await users.UpdateAsync(dto);
        await users.DeleteAsync(new EntityDto<long>(deleted.Id));
        await users.Activate(new EntityDto<long>(deactivated.Id));

        (await ReasonAsync(deactivated.Id)).ShouldBe(RefreshTokenRevokeReason.UserInactive);
        (await ReasonAsync(updated.Id)).ShouldBe(RefreshTokenRevokeReason.UserInactive);
        (await ReasonAsync(deleted.Id)).ShouldBe(RefreshTokenRevokeReason.UserInactive);
        (await ReasonAsync(untouched.Id)).ShouldBeNull();
        // Sessions that hold the old stamp stay ended after the activation
        await UsingDbContextAsync(async context =>
        {
            foreach (var before in new[] { deactivated, updated })
            {
                (await context.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == before.Id))
                    .SecurityStamp.ShouldNotBe(before.SecurityStamp);
            }
        });
    }

    [Fact]
    public async Task Changing_The_Password_Should_Revoke_The_Sessions()
    {
        var admin = await GetCurrentUserAsync();
        await IssueAsync(admin);

        await Resolve<IProfileAppService>().ChangePassword(
            new ChangePasswordDto { CurrentPassword = TestAdminPassword, NewPassword = NewPassword });

        (await ReasonAsync(admin.Id)).ShouldBe(RefreshTokenRevokeReason.PasswordChanged);
    }

    [Fact]
    public async Task Resetting_A_Password_Should_Revoke_The_Sessions_Of_That_User()
    {
        LoginAsHostAdmin();
        var user = await CreateUserWithSessionAsync("reset");

        await Resolve<IUserAppService>().ResetPassword(
            new ResetPasswordDto { AdminPassword = TestAdminPassword, UserId = user.Id, NewPassword = NewPassword });

        (await ReasonAsync(user.Id)).ShouldBe(RefreshTokenRevokeReason.PasswordChanged);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Deactivating_Or_Deleting_A_Clinic_Should_Revoke_Its_Sessions(bool delete)
    {
        var admin = await GetCurrentUserAsync();
        await IssueAsync(admin);
        LoginAsHostAdmin();
        var tenants = Resolve<ITenantAppService>();

        if (delete)
        {
            await tenants.DeleteAsync(new EntityDto<int>(1));
        }
        else
        {
            var tenant = await tenants.GetAsync(new EntityDto<int>(1));
            tenant.IsActive = false;
            await tenants.UpdateAsync(tenant);
        }

        (await ReasonAsync(admin.Id)).ShouldBe(RefreshTokenRevokeReason.TenantInactive);
    }

    [Fact]
    public async Task Users_Should_Get_A_Type_Where_They_Are_Created()
    {
        LoginAsHostAdmin();
        await Resolve<ITenantAppService>().CreateAsync(new CreateTenantDto
        {
            TenancyName = "Another",
            Name = "Another",
            AdminEmailAddress = "admin@another.example",
            AdminPhoneNumber = "01012345678",
            AdminPassword = TestAdminPassword,
            IsActive = true
        });
        await Resolve<IUserAppService>().CreateAsync(NewUser("staff"));

        await UsingDbContextAsync(async context =>
        {
            var users = await context.Users.IgnoreQueryFilters().ToListAsync();

            users.Single(u => u.UserName == "staff").UserType.ShouldBe(UserType.PlatformStaff);
            users.Where(u => u.UserName == "admin" && u.TenantId == null).Single().UserType.ShouldBe(UserType.PlatformStaff);

            // The seeded clinic admin and the admin of the new clinic.
            var clinicAdmins = users.Where(u => u.UserName == "admin" && u.TenantId != null).ToList();
            clinicAdmins.Count.ShouldBe(2);
            clinicAdmins.ShouldAllBe(u => u.UserType == UserType.Doctor);
        });
    }

    private static CreateUserDto NewUser(string name)
    {
        return new CreateUserDto
        {
            UserName = name,
            Name = name,
            Surname = name,
            EmailAddress = name + "@example.com",
            Password = TestAdminPassword,
            IsActive = true
        };
    }

    private async Task<User> CreateUserWithSessionAsync(string name)
    {
        var dto = await Resolve<IUserAppService>().CreateAsync(NewUser(name));
        var user = await UsingDbContextAsync(context => context.Users.SingleAsync(u => u.Id == dto.Id));
        await IssueAsync(user);
        return user;
    }

    private async Task IssueAsync(User user)
    {
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();
        await Resolve<RefreshTokenManager>().IssueAsync(user, LoginClient.Portal, false, null);
        await unitOfWork.CompleteAsync();
    }

    private Task<RefreshTokenRevokeReason?> ReasonAsync(long userId)
    {
        return UsingDbContextAsync(async context =>
            (await context.RefreshTokens.SingleAsync(t => t.UserId == userId)).RevokeReason);
    }
}
