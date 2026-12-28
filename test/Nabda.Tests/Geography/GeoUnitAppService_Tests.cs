using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.UI;
using Castle.MicroKernel.Registration;
using Microsoft.EntityFrameworkCore;
using Nabda.Geography;
using Nabda.Geography.Dto;
using NSubstitute;
using Shouldly;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Geography;

public class GeoUnitAppService_Tests : NabdaTestBase
{
    private readonly IGeoUnitAppService _service;

    public GeoUnitAppService_Tests()
    {
        _service = Resolve<IGeoUnitAppService>();
        LoginAsHostAdmin();
    }

    [Fact]
    public async Task A_Clinic_User_Should_Not_Manage_Geography_But_Anyone_May_Look_It_Up()
    {
        LoginAsDefaultTenantAdmin();

        await Should.ThrowAsync<AbpAuthorizationException>(() => _service.GetAllAsync(new PagedGeoUnitRequestDto()));
        await Should.ThrowAsync<AbpAuthorizationException>(
            () => CreateAsync(GeoLevel.Country, null, "دولة", "Country"));

        AbpSession.UserId = null;
        AbpSession.TenantId = null;
        (await ChildrenAsync(null)).ShouldContain("Egypt");
    }

    [Fact]
    public async Task Seeding_Should_Load_The_Nine_Centres_Of_Qena_With_Their_Villages()
    {
        await UsingDbContextAsync(async context =>
        {
            var centres = await context.GeoUnits.Where(u => u.Parent.Code == "EG-27").ToListAsync();

            centres.Select(c => c.NameAr).OrderBy(n => n).ShouldBe(
                new[] { "قنا", "نجع حمادي", "دشنا", "الوقف", "فرشوط", "أبوتشت", "قفط", "قوص", "نقادة" }
                    .OrderBy(n => n));

            foreach (var centre in centres)
            {
                (await context.GeoUnits.CountAsync(u => u.ParentId == centre.Id && u.Level == GeoLevel.Village))
                    .ShouldBeGreaterThan(0);
            }
        });
    }

    [Theory]
    [InlineData(GeoLevel.Country, null, true)]
    [InlineData(GeoLevel.Governorate, GeoLevel.Country, true)]
    [InlineData(GeoLevel.Markaz, GeoLevel.Governorate, true)]
    [InlineData(GeoLevel.City, GeoLevel.Markaz, true)]
    [InlineData(GeoLevel.Village, GeoLevel.Markaz, true)]
    [InlineData(GeoLevel.Area, GeoLevel.City, true)]
    [InlineData(GeoLevel.Area, GeoLevel.Village, true)]
    [InlineData(GeoLevel.Country, GeoLevel.Country, false)]
    [InlineData(GeoLevel.Markaz, GeoLevel.Country, false)]
    [InlineData(GeoLevel.Village, GeoLevel.City, false)]
    [InlineData(GeoLevel.Area, GeoLevel.Markaz, false)]
    [InlineData(GeoLevel.Governorate, null, false)]
    public void A_Parent_Should_Be_Of_The_Right_Level(GeoLevel level, GeoLevel? parentLevel, bool valid)
    {
        GeoUnit.IsValidParent(level, parentLevel).ShouldBe(valid);
    }

    [Fact]
    public async Task Wrong_Parents_Should_Be_Rejected_So_There_Are_No_Cycles()
    {
        var (country, governorate, markaz, _) = await CreateTreeAsync();

        await Should.ThrowAsync<UserFriendlyException>(
            () => CreateAsync(GeoLevel.Markaz, country, "مركز", "Misplaced"));
        await Should.ThrowAsync<UserFriendlyException>(
            () => CreateAsync(GeoLevel.Village, 999999, "قرية", "Orphan"));

        // Under itself, or under its own child.
        foreach (var parentId in new[] { governorate, markaz })
        {
            await Should.ThrowAsync<UserFriendlyException>(() => _service.UpdateAsync(
                new UpdateGeoUnitDto { Id = governorate, ParentId = parentId, NameAr = "محافظة", NameEn = "Gov" }));
        }
    }

    [Fact]
    public async Task Names_Should_Be_Unique_Under_One_Parent()
    {
        var (_, governorate, markaz, _) = await CreateTreeAsync();
        var other = await CreateAsync(GeoLevel.Markaz, governorate, "مركز آخر", "Other markaz");

        await Should.ThrowAsync<UserFriendlyException>(
            () => CreateAsync(GeoLevel.Village, markaz, "قريه", "Another"));
        await Should.ThrowAsync<UserFriendlyException>(
            () => CreateAsync(GeoLevel.Village, markaz, "ثانية", "VILLAGE"));

        await CreateAsync(GeoLevel.Village, other, "قرية", "Village");
    }

    [Fact]
    public async Task A_Unit_With_Children_Or_In_Use_Should_Be_Deactivated_Not_Deleted()
    {
        var (_, _, markaz, village) = await CreateTreeAsync();

        await Should.ThrowAsync<UserFriendlyException>(() => _service.DeleteAsync(new EntityDto(markaz)));
        await _service.DeactivateAsync(new EntityDto(markaz));

        var usage = Substitute.For<IGeoUnitUsage>();
        usage.IsInUseAsync(village).Returns(true);
        LocalIocManager.IocContainer.Register(Component.For<IGeoUnitUsage>().Instance(usage));
        await Should.ThrowAsync<UserFriendlyException>(() => _service.DeleteAsync(new EntityDto(village)));

        usage.IsInUseAsync(village).Returns(false);
        await _service.DeleteAsync(new EntityDto(village));
        await _service.DeleteAsync(new EntityDto(markaz));
    }

    [Fact]
    public async Task Public_Lookup_Should_Hide_Inactive_Units_And_Everything_Under_Them()
    {
        var (country, governorate, markaz, village) = await CreateTreeAsync();
        var area = await CreateAsync(GeoLevel.Area, village, "منطقة", "Area");

        (await ChildrenAsync(village)).ShouldBe(new[] { "Area" }); // fills the cache

        await _service.DeactivateAsync(new EntityDto(governorate));
        (await ChildrenAsync(country)).ShouldBeEmpty();
        (await ChildrenAsync(governorate)).ShouldBeEmpty();
        (await ChildrenAsync(markaz)).ShouldBeEmpty();
        (await ChildrenAsync(village)).ShouldBeEmpty();

        await _service.ActivateAsync(new EntityDto(governorate));
        (await ChildrenAsync(village)).ShouldBe(new[] { "Area" });

        await _service.UpdateAsync(new UpdateGeoUnitDto
            { Id = area, ParentId = village, NameAr = "منطقة", NameEn = "Renamed" });
        (await ChildrenAsync(village)).ShouldBe(new[] { "Renamed" });

        await _service.DeleteAsync(new EntityDto(area));
        (await ChildrenAsync(village)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Path_Should_Lead_From_The_Country_To_The_Unit_Unless_It_Is_Hidden()
    {
        var (_, governorate, markaz, village) = await CreateTreeAsync();

        (await PathAsync(village)).ShouldBe(new[] { "Testland", "Gov", "Markaz", "Village" });
        (await PathAsync(markaz)).ShouldBe(new[] { "Testland", "Gov", "Markaz" });
        (await PathAsync(int.MaxValue)).ShouldBeEmpty();

        await _service.DeactivateAsync(new EntityDto(governorate));
        (await PathAsync(village)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Admin_List_Should_Search_In_Arabic()
    {
        var page = await _service.GetAllAsync(
            new PagedGeoUnitRequestDto { Keyword = "ابوتشت", Level = GeoLevel.Markaz });

        page.Items.Single().NameEn.ShouldBe("Abu Tesht");
    }

    private async Task<(int Country, int Governorate, int Markaz, int Village)> CreateTreeAsync()
    {
        var country = await CreateAsync(GeoLevel.Country, null, "دولة", "Testland");
        var governorate = await CreateAsync(GeoLevel.Governorate, country, "محافظة", "Gov");
        var markaz = await CreateAsync(GeoLevel.Markaz, governorate, "مركز", "Markaz");
        var village = await CreateAsync(GeoLevel.Village, markaz, "قرية", "Village");
        return (country, governorate, markaz, village);
    }

    private async Task<int> CreateAsync(GeoLevel level, int? parentId, string nameAr, string nameEn)
    {
        return (await _service.CreateAsync(
            new CreateGeoUnitDto { Level = level, ParentId = parentId, NameAr = nameAr, NameEn = nameEn })).Id;
    }

    private async Task<string[]> PathAsync(int id)
    {
        return (await _service.GetActivePathAsync(new EntityDto(id))).Items.Select(u => u.NameEn).ToArray();
    }

    private async Task<string[]> ChildrenAsync(int? parentId)
    {
        return (await _service.GetActiveChildrenAsync(new GetActiveChildrenInput { ParentId = parentId }))
            .Items.Select(u => u.NameEn).ToArray();
    }
}
