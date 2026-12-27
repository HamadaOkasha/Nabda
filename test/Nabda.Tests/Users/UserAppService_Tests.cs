using Abp.Application.Services.Dto;
using Abp.Domain.Entities;
using Abp.Localization;
using Abp.UI;
using Nabda.Authorization.Users;
using Nabda.Users;
using Nabda.Users.Dto;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using System;
using System.Linq;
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

    [Theory]
    [InlineData("Get", UserType.Applicant)]
    [InlineData("Get", UserType.Patient)]
    [InlineData("Update", UserType.Applicant)]
    [InlineData("Update", UserType.Patient)]
    [InlineData("Delete", UserType.Applicant)]
    [InlineData("Delete", UserType.Patient)]
    [InlineData("Activate", UserType.Applicant)]
    [InlineData("Activate", UserType.Patient)]
    [InlineData("DeActivate", UserType.Applicant)]
    [InlineData("DeActivate", UserType.Patient)]
    [InlineData("ResetPassword", UserType.Applicant)]
    [InlineData("ResetPassword", UserType.Patient)]
    public async Task Without_A_Tenant_Applicants_And_Patients_Should_Not_Be_Found(string action, UserType type)
    {
        // Activate is tried on an inactive account, everything else on an active one
        var user = await AddHostUserAsync(type, isActive: action != "Activate");
        var input = new EntityDto<long>(user.Id);

        Func<Task> act = action switch
        {
            "Get" => () => _userAppService.GetAsync(input),
            "Update" => () => _userAppService.UpdateAsync(Changed(user)),
            "Delete" => () => _userAppService.DeleteAsync(input),
            "Activate" => () => _userAppService.Activate(input),
            "DeActivate" => () => _userAppService.DeActivate(input),
            _ => () => _userAppService.ResetPassword(new ResetPasswordDto
            {
                AdminPassword = TestAdminPassword,
                UserId = user.Id,
                NewPassword = "Second-Passw0rd"
            })
        };

        await Should.ThrowAsync<EntityNotFoundException>(act);

        var stored = await UsingDbContextAsync(context => context.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id));
        (stored.Name, stored.IsActive, stored.IsDeleted, stored.Password, stored.SecurityStamp)
            .ShouldBe((user.Name, user.IsActive, false, user.Password, user.SecurityStamp));
    }

    [Fact]
    public async Task Without_A_Tenant_Only_Platform_Staff_Should_Be_Listed_And_Managed()
    {
        var staff = await AddHostUserAsync(UserType.PlatformStaff, isActive: false);
        await AddHostUserAsync(UserType.Applicant);
        await AddHostUserAsync(UserType.Patient);

        var list = await _userAppService.GetAllAsync(new PagedUserResultRequestDto { MaxResultCount = 20 });
        await _userAppService.Activate(new EntityDto<long>(staff.Id));

        list.Items.Select(u => u.UserName).ShouldBe(new[] { "admin", staff.UserName }, ignoreOrder: true);
        list.TotalCount.ShouldBe(2);
        (await _userAppService.GetAsync(new EntityDto<long>(staff.Id))).IsActive.ShouldBeTrue();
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

        using (CultureInfoHelper.Use("en"))
        {
            var exception = await Should.ThrowAsync<UserFriendlyException>(() => _userAppService.ResetPassword(input));

            exception.Message.ShouldContain("admin password");
        }
    }

    private Task<User> AddHostUserAsync(UserType type, bool isActive = true)
    {
        return UsingDbContextAsync(null, context =>
        {
            var user = new User
            {
                UserType = type,
                UserName = "host." + type,
                Name = type.ToString(),
                Surname = "Test",
                EmailAddress = $"host.{type}@example.com",
                Password = "not-a-hash",
                IsActive = isActive
            };
            user.SetNormalizedNames();
            return Task.FromResult(context.Users.Add(user).Entity);
        });
    }

    private static UserDto Changed(User user)
    {
        return new UserDto
        {
            Id = user.Id,
            UserName = user.UserName,
            Name = "changed",
            Surname = user.Surname,
            EmailAddress = user.EmailAddress,
            IsActive = user.IsActive
        };
    }
}
