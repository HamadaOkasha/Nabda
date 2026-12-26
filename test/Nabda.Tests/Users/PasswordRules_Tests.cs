using Abp.UI;
using Nabda.Users;
using Nabda.Users.Dto;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Users;

public class PasswordRules_Tests : NabdaTestBase
{
    private readonly IUserAppService _userAppService;

    public PasswordRules_Tests()
    {
        LoginAsHostAdmin();
        _userAppService = Resolve<IUserAppService>();
    }

    private Task<UserDto> CreateUserAsync(string password)
    {
        return _userAppService.CreateAsync(new CreateUserDto
        {
            EmailAddress = "jane@example.com",
            IsActive = true,
            Name = "Jane",
            Surname = "Doe",
            Password = password,
            UserName = "jane.doe"
        });
    }

    [Fact]
    public async Task Seven_Characters_Should_Be_Refused()
    {
        await Should.ThrowAsync<UserFriendlyException>(() => CreateUserAsync("abcdefg"));
    }

    [Fact]
    public async Task Eight_Characters_Should_Be_Accepted()
    {
        (await CreateUserAsync("abcdefgh")).Id.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task ResetPassword_Should_Change_The_Security_Stamp()
    {
        var user = await CreateUserAsync("First-Passw0rd");
        var before = await UsingDbContextAsync(context => context.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id));

        await _userAppService.ResetPassword(new ResetPasswordDto
        {
            AdminPassword = TestAdminPassword,
            UserId = user.Id,
            NewPassword = "Second-Passw0rd"
        });

        var after = await UsingDbContextAsync(context => context.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id));
        after.SecurityStamp.ShouldNotBe(before.SecurityStamp);
        new PasswordHasher<Nabda.Authorization.Users.User>()
            .VerifyHashedPassword(after, after.Password, "Second-Passw0rd")
            .ShouldBe(PasswordVerificationResult.Success);
    }

    [Fact]
    public async Task ResetPassword_Should_Refuse_A_Weak_Password()
    {
        var user = await CreateUserAsync("First-Passw0rd");
        var before = await UsingDbContextAsync(context => context.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id));

        await Should.ThrowAsync<UserFriendlyException>(() => _userAppService.ResetPassword(new ResetPasswordDto
        {
            AdminPassword = TestAdminPassword,
            UserId = user.Id,
            NewPassword = "short"
        }));

        var after = await UsingDbContextAsync(context => context.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id));
        after.Password.ShouldBe(before.Password);
    }
}
