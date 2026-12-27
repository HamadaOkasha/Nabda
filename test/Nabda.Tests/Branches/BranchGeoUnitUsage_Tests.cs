using Abp.Domain.Repositories;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Branches;
using Nabda.Geography;
using Nabda.Tests.Isolation;
using Shouldly;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Branches;

public class BranchGeoUnitUsage_Tests : IsolationTestBase
{
    [Theory]
    [InlineData(null, 10)]
    [InlineData(1, null)]
    public async Task A_Unit_With_A_Branch_Should_Not_Be_Deleted_By_Platform_Staff(int? tenantId, int? doctorId)
    {
        var unitId = await CreateUnitAsync();
        var branchId = await ActAsAsync(tenantId, doctorId, async (_, context) =>
        {
            var branch = new Branch
            {
                TenantId = tenantId, OwnerDoctorId = doctorId ?? 12, GeoUnitId = unitId, Name = "b", Address = "a"
            };
            context.Branches.Add(branch);
            await context.SaveChangesAsync();
            return branch.Id;
        });

        await Should.ThrowAsync<UserFriendlyException>(() => DeleteUnitAsync(unitId));

        // A deleted branch no longer counts
        await ActAsAsync(tenantId, doctorId, async (_, context) =>
            context.Remove(await context.Branches.SingleAsync(b => b.Id == branchId)));
        await DeleteUnitAsync(unitId);
    }

    [Fact]
    public async Task The_Check_Should_Leave_The_Filters_On_And_Say_Only_Yes_Or_No()
    {
        var unitId = await CreateUnitAsync();
        await ActAsAsync(null, 10, (_, context) =>
        {
            context.Branches.Add(new Branch { OwnerDoctorId = 10, GeoUnitId = unitId, Name = "b", Address = "a" });
            return Task.CompletedTask;
        });

        await ActAsAsync(null, null, async (_, context) =>
        {
            var usage = new BranchGeoUnitUsage(Resolve<IRepository<Branch>>(), Resolve<Abp.Domain.Uow.IUnitOfWorkManager>());
            (await usage.IsInUseAsync(unitId)).ShouldBeTrue();
            (await usage.IsInUseAsync(unitId + 1)).ShouldBeFalse();
            (await context.Branches.CountAsync()).ShouldBe(0);
        });
    }

    [Theory]
    [InlineData(GeoLevel.Governorate, true, false)]
    [InlineData(GeoLevel.Markaz, true, true)]
    [InlineData(GeoLevel.Area, true, true)]
    [InlineData(GeoLevel.City, false, false)]
    public void A_Branch_Needs_An_Active_Unit_Of_Markaz_Level_Or_Lower(GeoLevel level, bool active, bool expected)
    {
        Branch.CanBeIn(new GeoUnit { Level = level, IsActive = active }).ShouldBe(expected);
    }

    private Task<int> CreateUnitAsync()
    {
        return ActAsAsync(null, null, async (_, context) =>
        {
            var unit = new GeoUnit
            {
                Level = GeoLevel.Markaz, NameAr = "مركز", NameEn = "Markaz", NormalizedName = "مركز"
            };
            context.GeoUnits.Add(unit);
            await context.SaveChangesAsync();
            return unit.Id;
        });
    }

    private Task DeleteUnitAsync(int unitId)
    {
        return ActAsAsync(null, null, async (_, _) =>
        {
            var unit = await Resolve<IRepository<GeoUnit>>().GetAsync(unitId);
            await Resolve<GeoUnitManager>().DeleteAsync(unit);
        });
    }
}
