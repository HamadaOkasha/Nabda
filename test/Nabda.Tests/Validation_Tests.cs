using Abp.Application.Services.Dto;
using Abp.Runtime.Validation;
using Nabda.Roles;
using Nabda.Roles.Dto;
using Nabda.Users;
using Nabda.Users.Dto;
using Shouldly;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests;

public class Validation_Tests : NabdaTestBase
{
    private readonly IUserAppService _userAppService;

    public Validation_Tests()
    {
        LoginAsHostAdmin();
        _userAppService = Resolve<IUserAppService>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("userName ASC")]
    [InlineData("name desc,EmailAddress")]
    public async Task A_Listed_Sorting_Should_Be_Accepted(string sorting)
    {
        var output = await _userAppService.GetAllAsync(new PagedUserResultRequestDto { Sorting = sorting });

        output.Items.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("Password")]
    [InlineData("UserName SIDEWAYS")]
    [InlineData("UserName,")]
    [InlineData(" ")]
    [InlineData("Roles.Count()")]
    public async Task Any_Other_Sorting_Should_Be_Rejected(string sorting)
    {
        await Should.ThrowAsync<AbpValidationException>(
            () => _userAppService.GetAllAsync(new PagedUserResultRequestDto { Sorting = sorting }));
    }

    [Fact]
    public async Task A_Page_Of_More_Than_100_Rows_Should_Be_Rejected()
    {
        await _userAppService.GetAllAsync(new PagedUserResultRequestDto { MaxResultCount = 100 });

        await Should.ThrowAsync<AbpValidationException>(
            () => _userAppService.GetAllAsync(new PagedUserResultRequestDto { MaxResultCount = 101 }));
    }

    [Fact]
    public async Task Users_Should_Be_Filtered_By_Role()
    {
        var role = await Resolve<IRoleAppService>().CreateAsync(new CreateRoleDto { Name = "Nurse", DisplayName = "Nurse" });
        await _userAppService.CreateAsync(new CreateUserDto
        {
            UserName = "nurse.one",
            Name = "Nurse",
            Surname = "One",
            EmailAddress = "nurse@example.com",
            Password = TestAdminPassword,
            RoleNames = new[] { "NURSE" }
        });

        var output = await _userAppService.GetAllAsync(new PagedUserResultRequestDto { RoleId = role.Id });

        output.TotalCount.ShouldBe(1);
        output.Items.Single().UserName.ShouldBe("nurse.one");
    }
}
