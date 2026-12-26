using Abp.Domain.Repositories;
using Abp.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using Nabda.EntityFrameworkCore.Seed.Geography;
using Nabda.Geography;
using Shouldly;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class Geography_Tests : NabdaSqlTestBase
{
    public Geography_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task Importing_Again_Should_Change_Nothing_And_Keep_Admin_Edits()
    {
        await ImportAsync(i => i.ImportAll());
        var count = await CountAsync();

        var (renamed, deleted) = await InUnitOfWorkAsync(async () =>
        {
            var units = Resolve<IRepository<GeoUnit>>();
            var village = await units.FirstOrDefaultAsync(u => u.Code == "EG-270403");
            village.NameAr = village.NormalizedName = "اسم معدل";
            village.NameEn = "Edited";
            village.IsActive = false;

            var other = await units.FirstOrDefaultAsync(u => u.Code == "EG-270404");
            await units.DeleteAsync(other);
            return (village.Id, other.Code);
        });

        await ImportAsync(i => i.ImportAll());

        (await CountAsync()).ShouldBe(count - 1);
        await InUnitOfWorkAsync(async () =>
        {
            var units = Resolve<IRepository<GeoUnit>>();
            var village = await units.GetAsync(renamed);
            village.NameEn.ShouldBe("Edited");
            village.IsActive.ShouldBeFalse();
            (await units.CountAsync(u => u.Code == deleted)).ShouldBe(0);
        });
    }

    [Fact]
    public async Task Another_Governorate_Should_Load_From_Its_Own_File()
    {
        await ImportAsync(i => i.ImportAll());

        const string file = """
            {"units":[
              {"code":"T-GOV","parentCode":"EG","level":"Governorate","nameAr":"محافظة تجريبية","nameEn":"Test Gov"},
              {"code":"T-M","parentCode":"T-GOV","level":"Markaz","nameAr":"مركز تجريبي","nameEn":"Test Markaz"}
            ]}
            """;
        await ImportAsync(i => i.Import(new MemoryStream(Encoding.UTF8.GetBytes(file))));

        (await InUnitOfWorkAsync(() => Resolve<IRepository<GeoUnit>>()
                .CountAsync(u => u.Code == "T-M" && u.Parent.Parent.Code == "EG")))
            .ShouldBe(1);

        const string mistyped = """
            {"units":[{"code":"T-X","parentCode":"T-NONE","level":"Markaz","nameAr":"خطأ","nameEn":"Typo"}]}
            """;
        await Should.ThrowAsync<InvalidDataException>(
            () => ImportAsync(i => i.Import(new MemoryStream(Encoding.UTF8.GetBytes(mistyped)))));

        await Should.ThrowAsync<DbUpdateException>(() => InUnitOfWorkAsync(async () =>
        {
            var units = Resolve<IRepository<GeoUnit>>();
            var parent = await units.FirstOrDefaultAsync(u => u.Code == "T-GOV");
            await units.InsertAsync(new GeoUnit
            {
                ParentId = parent.Id, Level = GeoLevel.Markaz, NameAr = "مركز تجريبي", NameEn = "Other",
                NormalizedName = "مركز تجريبي"
            });
        }));
    }

    private Task ImportAsync(System.Action<GeographyImporter> import)
    {
        return InUnitOfWorkAsync(async () =>
        {
            import(new GeographyImporter(await Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync()));
        });
    }

    private Task<int> CountAsync()
    {
        return InUnitOfWorkAsync(() => Resolve<IRepository<GeoUnit>>().CountAsync());
    }
}
