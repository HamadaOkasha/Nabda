using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Abp.MultiTenancy;
using Abp.Runtime.Security;
using Abp.Runtime.Session;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.EntityFrameworkCore;
using Nabda.EntityFrameworkCore.Seed;
using Nabda.MultiTenancy;
using Nabda.MultiTenancy.Dto;
using Shouldly;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class SingleDatabase_Tests : NabdaSqlTestBase
{
    public SingleDatabase_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task Tenant_With_A_Connection_String_Should_Use_The_Main_Database()
    {
        var tenantId = await InUnitOfWorkAsync(() => Resolve<IRepository<Tenant>>().InsertAndGetIdAsync(
            new Tenant("elsewhere", "Elsewhere")
            {
                ConnectionString = SimpleStringCipher.Instance.Encrypt("Server=nowhere.invalid;Database=Other;Connect Timeout=1")
            }));

        using (Resolve<IAbpSession>().Use(tenantId, null))
        {
            Resolve<IConnectionStringResolver>()
                .GetNameOrConnectionString(new ConnectionStringResolveArgs(MultiTenancySides.Tenant))
                .ShouldBe(Resolve<SqlTestDatabase>().ConnectionString);

            await InUnitOfWorkAsync(() => Resolve<IRepository<Role>>().CountAsync());
        }
    }

    [Fact]
    public async Task Creating_A_Tenant_Should_Save_It_And_Its_First_User()
    {
        var hostAdminId = await SeedAndGetHostAdminIdAsync();

        using (Resolve<IAbpSession>().Use(null, hostAdminId))
        {
            var tenant = await Resolve<ITenantAppService>().CreateAsync(NewTenant("created", "Created-Passw0rd"));

            (await CountAsync(context => context.Users.IgnoreQueryFilters().CountAsync(u => u.TenantId == tenant.Id)))
                .ShouldBe(1);
        }
    }

    [Fact]
    public async Task Rejected_Admin_Password_Should_Leave_No_Tenant()
    {
        var hostAdminId = await SeedAndGetHostAdminIdAsync();

        using (Resolve<IAbpSession>().Use(null, hostAdminId))
        {
            await Should.ThrowAsync<UserFriendlyException>(
                () => Resolve<ITenantAppService>().CreateAsync(NewTenant("rejected", "short")));
        }

        (await CountAsync(context => context.Tenants.IgnoreQueryFilters().CountAsync(t => t.TenancyName == "rejected")))
            .ShouldBe(0);
    }

    private static CreateTenantDto NewTenant(string tenancyName, string password)
    {
        return new CreateTenantDto
        {
            TenancyName = tenancyName,
            Name = tenancyName,
            AdminEmailAddress = "admin@" + tenancyName + ".test",
            AdminPhoneNumber = "01012345678",
            AdminPassword = password,
            IsActive = true
        };
    }

    private Task<long> SeedAndGetHostAdminIdAsync()
    {
        return InUnitOfWorkAsync(async () =>
        {
            var context = await Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
            SeedHelper.SeedHostDb(context, "Test-only-Passw0rd");

            return (await context.Users.IgnoreQueryFilters()
                .SingleAsync(u => u.TenantId == null && u.UserName == User.AdminUserName)).Id;
        });
    }

    private Task<int> CountAsync(System.Func<NabdaDbContext, Task<int>> query)
    {
        return InUnitOfWorkAsync(async () =>
            await query(await Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync()));
    }
}
