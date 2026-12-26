using Abp;
using Nabda.EntityFrameworkCore.Seed.Tenants;
using Shouldly;
using Xunit;

namespace Nabda.Tests.Seed;

public class InitialAdminPassword_Tests : NabdaTestBase
{
    [Fact]
    public void Should_Not_Need_A_Password_When_The_Admin_Exists()
    {
        UsingDbContext(context => new TenantRoleAndUserBuilder(context, 1, null).Create());
    }

    [Fact]
    public void Should_Fail_Without_A_Password_When_An_Admin_Must_Be_Created()
    {
        var exception = Should.Throw<AbpInitializationException>(
            () => UsingDbContext(context => new TenantRoleAndUserBuilder(context, 2, null).Create()));

        exception.Message.ShouldContain(NabdaConsts.InitialAdminPasswordKey);
        exception.Message.ShouldContain("App__InitialAdminPassword");
    }
}
