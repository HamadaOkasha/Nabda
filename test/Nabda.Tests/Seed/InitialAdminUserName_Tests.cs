using Abp;
using Nabda.Authorization.Users;
using Nabda.EntityFrameworkCore;
using Nabda.EntityFrameworkCore.Seed.Host;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Nabda.Tests.Seed;

public class InitialAdminUserName_Tests : NabdaTestBase
{
    private List<string> HostStaff(NabdaDbContext context)
    {
        return context.Users.IgnoreQueryFilters()
            .Where(u => u.TenantId == null && u.UserType == UserType.PlatformStaff)
            .Select(u => u.UserName)
            .ToList();
    }

    /// <summary>As in a new database. Deleting would not do: a deleted admin still counts.</summary>
    private void RemoveHostStaff()
    {
        UsingDbContext(context =>
        {
            foreach (var user in context.Users.IgnoreQueryFilters().Where(u => u.TenantId == null).ToList())
            {
                user.UserType = UserType.Patient;
                user.UserName = "former" + user.Id;
            }
        });
    }

    private void Seed(string userName)
    {
        AbpSession.TenantId = null;
        UsingDbContext(context => new HostRoleAndUserCreator(context, TestAdminPassword, userName).Create());
    }

    [Theory]
    [InlineData("platform.owner", "platform.owner")]
    [InlineData("  ", "admin")]
    [InlineData(null, "admin")]
    public void The_First_Host_Admin_Should_Take_The_Configured_Name(string configured, string expected)
    {
        RemoveHostStaff();

        Seed(configured);

        AbpSession.TenantId = null;
        UsingDbContext(context => HostStaff(context).ShouldBe(new[] { expected }));
    }

    [Fact]
    public void An_Existing_Database_Should_Keep_Its_Admin()
    {
        Seed("platform.owner");

        AbpSession.TenantId = null;
        UsingDbContext(context => HostStaff(context).ShouldBe(new[] { "admin" }));
    }

    [Theory]
    [InlineData("01012345678")]
    [InlineData("platform owner")]
    public void A_Name_That_Could_Not_Be_Used_Should_Be_Refused(string name)
    {
        RemoveHostStaff();

        Should.Throw<AbpInitializationException>(() => Seed(name))
            .Message.ShouldContain(NabdaConsts.InitialAdminUserNameKey);
    }
}
