using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Nabda.Authorization.Users;
using Nabda.EntityFrameworkCore;
using Nabda.MultiTenancy;
using Shouldly;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class UserTypeMigration_Tests
{
    /// <summary>The last migration before users had a type.</summary>
    private const string BeforeUserType = "20250528073026_Upgraded_To_Abp_10_2";

    [Fact]
    public async Task Existing_Users_Should_Get_A_Type()
    {
        // Its own database, because it goes back to an older schema.
        var database = new SqlTestDatabase();

        try
        {
            await database.CreateAsync();

            var options = new DbContextOptionsBuilder<NabdaDbContext>();
            NabdaDbContextConfigurer.Configure(options, database.ConnectionString);
            await using var context = new NabdaDbContext(options.Options);

            var tenant = new Tenant("clinic", "Clinic");
            context.Tenants.Add(tenant);
            await context.SaveChangesAsync();
            context.Users.AddRange(NewUser("staff", null), NewUser("member", tenant.Id));
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(BeforeUserType);
            await migrator.MigrateAsync();

            var types = await context.Users.IgnoreQueryFilters()
                .OrderBy(u => u.UserName)
                .Select(u => new { u.UserName, u.UserType })
                .ToListAsync();

            types.ShouldBe(new[]
            {
                new { UserName = "member", UserType = UserType.Doctor },
                new { UserName = "staff", UserType = UserType.PlatformStaff }
            });
        }
        finally
        {
            await database.DropAsync();
        }
    }

    private static User NewUser(string name, int? tenantId)
    {
        var user = new User
        {
            TenantId = tenantId,
            UserType = UserType.Applicant,
            UserName = name,
            Name = name,
            Surname = name,
            EmailAddress = name + "@example.com",
            Password = "not-a-real-hash"
        };
        user.SetNormalizedNames();
        return user;
    }
}
