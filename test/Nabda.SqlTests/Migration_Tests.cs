using Abp.Domain.Repositories;
using Abp.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.EntityFrameworkCore;
using Shouldly;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class Migration_Tests : NabdaSqlTestBase
{
    public Migration_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task Should_Apply_All_Migrations()
    {
        await InUnitOfWorkAsync(async () =>
        {
            var context = await Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();

            (await context.Database.GetAppliedMigrationsAsync()).ShouldNotBeEmpty();
            (await context.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();

            // Other tests may have seeded the shared database, so this only proves that the table can be queried.
            await Resolve<IRepository<User, long>>().CountAsync();
        });
    }
}
