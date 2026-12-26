using Abp.UI;
using Nabda.Users;
using Nabda.Users.Dto;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Users;

public class UserAppService_Tests : NabdaTestBase
{
    private readonly IUserAppService _userAppService;

    public UserAppService_Tests()
    {
        LoginAsHostAdmin();
        _userAppService = Resolve<IUserAppService>();
    }

    [Fact]
    public async Task GetUsers_Test()
    {
        // Act
        var output = await _userAppService.GetAllAsync(new PagedUserResultRequestDto { MaxResultCount = 20, SkipCount = 0 });

        // Assert
        output.Items.Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task CreateUser_Test()
    {
        // Act
        await _userAppService.CreateAsync(
            new CreateUserDto
            {
                EmailAddress = "john@volosoft.com",
                IsActive = true,
                Name = "John",
                Surname = "Nash",
                Password = TestAdminPassword,
                UserName = "john.nash"
            });

        await UsingDbContextAsync(async context =>
        {
            var johnNashUser = await context.Users.FirstOrDefaultAsync(u => u.UserName == "john.nash");
            johnNashUser.ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task ResetPassword_With_A_Wrong_Admin_Password_Should_Say_So()
    {
        var input = new ResetPasswordDto { AdminPassword = "not-the-password", UserId = 1, NewPassword = "new-password-1" };

        var exception = await Should.ThrowAsync<UserFriendlyException>(() => _userAppService.ResetPassword(input));

        exception.Message.ShouldContain("admin password");
    }
}
