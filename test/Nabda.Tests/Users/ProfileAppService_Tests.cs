using Abp.Authorization;
using Abp.Localization;
using Abp.Runtime.Session;
using Abp.UI;
using Nabda.Authorization.Users;
using Nabda.Users;
using Nabda.Users.Dto;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Users;

public class ProfileAppService_Tests : NabdaTestBase
{
    private readonly IProfileAppService _profileAppService;

    public ProfileAppService_Tests()
    {
        _profileAppService = Resolve<IProfileAppService>();
    }

    [Fact]
    public async Task User_Without_Permissions_Should_Change_Own_Password_And_Language()
    {
        await Resolve<IUserAppService>().CreateAsync(new CreateUserDto
        {
            EmailAddress = "plain@example.com",
            IsActive = true,
            Name = "Plain",
            Surname = "User",
            Password = TestAdminPassword,
            UserName = "plain.user"
        });
        LoginAsTenant("Default", "plain.user");
        var oldHash = (await GetCurrentUserAsync()).Password;

        await _profileAppService.ChangePassword(new ChangePasswordDto
        {
            CurrentPassword = TestAdminPassword,
            NewPassword = "Another-Passw0rd"
        });
        await _profileAppService.ChangeLanguage(new ChangeUserLanguageDto { LanguageName = "fr" });

        (await GetCurrentUserAsync()).Password.ShouldNotBe(oldHash);
        var userId = AbpSession.GetUserId();
        await UsingDbContextAsync(async context =>
        {
            var language = await context.Settings.SingleAsync(s => s.UserId == userId && s.Name == LocalizationSettingNames.DefaultLanguage);
            language.Value.ShouldBe("fr");
        });
    }

    [Fact]
    public async Task Wrong_Current_Password_Should_Be_Refused()
    {
        var oldHash = (await GetCurrentUserAsync()).Password;

        await Should.ThrowAsync<UserFriendlyException>(() => _profileAppService.ChangePassword(new ChangePasswordDto
        {
            CurrentPassword = "not-the-password",
            NewPassword = "Another-Passw0rd"
        }));

        (await GetCurrentUserAsync()).Password.ShouldBe(oldHash);
    }

    [Fact]
    public async Task Host_User_Should_Change_Own_Password()
    {
        LoginAsHostAdmin();
        var oldHash = (await GetCurrentUserAsync()).Password;

        await _profileAppService.ChangePassword(new ChangePasswordDto
        {
            CurrentPassword = TestAdminPassword,
            NewPassword = "Another-Passw0rd"
        });

        (await GetCurrentUserAsync()).Password.ShouldNotBe(oldHash);
    }

    [Fact]
    public async Task Anonymous_Caller_Should_Be_Refused()
    {
        AbpSession.UserId = null;

        await Should.ThrowAsync<AbpAuthorizationException>(
            () => _profileAppService.ChangeLanguage(new ChangeUserLanguageDto { LanguageName = "fr" }));
        await Should.ThrowAsync<AbpAuthorizationException>(
            () => _profileAppService.ChangePassword(new ChangePasswordDto { CurrentPassword = "a", NewPassword = "b" }));
    }
}
