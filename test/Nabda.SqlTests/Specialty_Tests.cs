using Abp.Domain.Repositories;
using Abp.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using Nabda.EntityFrameworkCore.Seed.Host;
using Nabda.Specialties;
using Shouldly;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class Specialty_Tests : NabdaSqlTestBase
{
    public Specialty_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task Database_Should_Reject_A_Duplicate_Name_And_Seeding_Should_Keep_Admin_Changes()
    {
        await SeedAsync();

        var renamed = await InUnitOfWorkAsync(async () =>
        {
            var specialty = await Resolve<IRepository<Specialty>>().FirstOrDefaultAsync(s => s.NameEn == "Dentistry");
            specialty.NameEn = "Teeth";
            specialty.IsActive = false;
            return specialty.Id;
        });
        var count = await CountAsync();

        await SeedAsync();

        (await CountAsync()).ShouldBe(count);
        await InUnitOfWorkAsync(async () =>
        {
            var specialty = await Resolve<IRepository<Specialty>>().GetAsync(renamed);
            specialty.NameEn.ShouldBe("Teeth");
            specialty.IsActive.ShouldBeFalse();
        });

        await Should.ThrowAsync<DbUpdateException>(() => InUnitOfWorkAsync(() =>
            Resolve<IRepository<Specialty>>().InsertAsync(
                new Specialty { NameAr = "أسنان", NameEn = "Another", NormalizedName = "اسنان" })));
    }

    private Task SeedAsync()
    {
        return InUnitOfWorkAsync(async () =>
            new DefaultSpecialtiesCreator(
                await Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync()).Create());
    }

    private Task<int> CountAsync()
    {
        return InUnitOfWorkAsync(() => Resolve<IRepository<Specialty>>().CountAsync());
    }
}
