using Abp.Runtime.Validation;
using Nabda.Authorization.Users;
using Nabda.MultiTenancy;
using Nabda.MultiTenancy.Dto;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.MultiTenancy;

public class TenantAppService_Tests : NabdaTestBase
{
    [Fact]
    public void Create_Input_Should_Not_Accept_A_Connection_String()
    {
        typeof(CreateTenantDto).GetProperty("ConnectionString").ShouldBeNull();
    }

    [MultiTenantFact]
    public async Task New_Tenant_Admin_Should_Have_The_Given_Password()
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

        await UsingDbContextAsync(tenant.Id, async context =>
        {
            var admin = await context.Users.SingleAsync(u => u.TenantId == tenant.Id && u.UserName == "admin");
            new PasswordHasher<User>()
                .VerifyHashedPassword(admin, admin.Password, "Acme-Passw0rd")
                .ShouldBe(PasswordVerificationResult.Success);
        });
    }

    [MultiTenantFact]
    public async Task Wrong_Admin_Phone_Number_Should_Be_Reported_On_Its_Field()
    {
        LoginAsHostAdmin();

        var exception = await Should.ThrowAsync<AbpValidationException>(() =>
            Resolve<ITenantAppService>().CreateAsync(new CreateTenantDto
            {
                TenancyName = "acme",
                Name = "Acme",
                AdminEmailAddress = "admin@acme.test",
                AdminPhoneNumber = "12345",
                AdminPassword = "Acme-Passw0rd",
                IsActive = true
            }));

        var error = exception.ValidationErrors.ShouldHaveSingleItem();
        error.MemberNames.Single().ShouldBe(nameof(CreateTenantDto.AdminPhoneNumber));
        error.ErrorMessage.ShouldNotBeNullOrEmpty();
        error.ErrorMessage.ShouldNotContain("InvalidPhoneNumber");
    }
}
