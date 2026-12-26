using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Runtime.Validation;
using Abp.UI;
using Castle.MicroKernel.Registration;
using Microsoft.EntityFrameworkCore;
using Nabda.Specialties;
using Nabda.Specialties.Dto;
using NSubstitute;
using Shouldly;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Specialties;

public class SpecialtyAppService_Tests : NabdaTestBase
{
    private readonly ISpecialtyAppService _service;

    public SpecialtyAppService_Tests()
    {
        _service = Resolve<ISpecialtyAppService>();
        LoginAsHostAdmin();
    }

    [Fact]
    public async Task A_Clinic_User_Should_Not_Manage_Specialties_But_Anyone_May_List_Them()
    {
        LoginAsDefaultTenantAdmin();

        await Should.ThrowAsync<AbpAuthorizationException>(() => _service.GetAllAsync(new PagedSpecialtyRequestDto()));
        await Should.ThrowAsync<AbpAuthorizationException>(() => _service.CreateAsync(Input("جديد", "New")));
        await Should.ThrowAsync<AbpAuthorizationException>(() => _service.DeleteAsync(new EntityDto(1)));

        AbpSession.UserId = null;
        AbpSession.TenantId = null;
        (await _service.GetActiveListAsync()).Items.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("اختبارية", "Other")]
    [InlineData("أختباريه", "Other")] // the same after normalization
    [InlineData("أخرى", "TESTING")]
    public async Task Names_Should_Be_Unique_Among_Rows_Not_Deleted(string nameAr, string nameEn)
    {
        var existing = await _service.CreateAsync(Input("اختبارية", "Testing"));

        await Should.ThrowAsync<UserFriendlyException>(() => _service.CreateAsync(Input(nameAr, nameEn)));

        var other = await _service.CreateAsync(Input("ثانية", "Second"));
        await Should.ThrowAsync<UserFriendlyException>(() => _service.UpdateAsync(
            new UpdateSpecialtyDto { Id = other.Id, NameAr = nameAr, NameEn = nameEn }));

        await _service.DeleteAsync(new EntityDto(existing.Id));
        await _service.CreateAsync(Input(nameAr, nameEn));
    }

    [Fact]
    public async Task Both_Names_Should_Be_Required()
    {
        await Should.ThrowAsync<AbpValidationException>(() => _service.CreateAsync(Input("", "Name")));
        await Should.ThrowAsync<AbpValidationException>(() => _service.CreateAsync(Input("اسم", " ")));
    }

    [Fact]
    public async Task List_Should_Be_Paged_Ordered_And_Searchable_In_Arabic()
    {
        await _service.CreateAsync(Input("إختبارية ثانية", "Zz Second", 2000));
        await _service.CreateAsync(Input("إختبارية أولى", "Zz First", 1000));

        var page = await _service.GetAllAsync(new PagedSpecialtyRequestDto { Keyword = "اختباريه", MaxResultCount = 1 });

        page.TotalCount.ShouldBe(2);
        page.Items.Single().NameEn.ShouldBe("Zz First");
        await Should.ThrowAsync<AbpValidationException>(
            () => _service.GetAllAsync(new PagedSpecialtyRequestDto { MaxResultCount = 101 }));
    }

    [Fact]
    public async Task Public_List_Should_Follow_Every_Change()
    {
        async Task<string[]> PublicNamesAsync() =>
            (await _service.GetActiveListAsync()).Items.Select(s => s.NameEn).ToArray();

        (await PublicNamesAsync()).ShouldNotContain("Cached"); // fills the cache

        var created = await _service.CreateAsync(Input("مخزن", "Cached"));
        (await PublicNamesAsync()).ShouldContain("Cached");

        await _service.UpdateAsync(new UpdateSpecialtyDto { Id = created.Id, NameAr = "مخزن", NameEn = "Renamed" });
        (await PublicNamesAsync()).ShouldContain("Renamed");

        await _service.DeactivateAsync(new EntityDto(created.Id));
        (await PublicNamesAsync()).ShouldNotContain("Renamed");

        await _service.ActivateAsync(new EntityDto(created.Id));
        (await PublicNamesAsync()).ShouldContain("Renamed");

        await _service.DeleteAsync(new EntityDto(created.Id));
        (await PublicNamesAsync()).ShouldNotContain("Renamed");
    }

    [Fact]
    public async Task A_Specialty_In_Use_Should_Be_Deactivated_Not_Deleted()
    {
        var created = await _service.CreateAsync(Input("مستخدم", "Used"));
        LocalIocManager.IocContainer.Register(
            Component.For<ISpecialtyUsage>().Instance(UsageOf(created.Id)));

        await Should.ThrowAsync<UserFriendlyException>(() => _service.DeleteAsync(new EntityDto(created.Id)));
        await _service.DeactivateAsync(new EntityDto(created.Id));

        await UsingDbContextAsync(async context =>
        {
            var specialty = await context.Specialties.SingleAsync(s => s.Id == created.Id);
            specialty.IsDeleted.ShouldBeFalse();
            specialty.IsActive.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task A_Usage_Check_Should_Be_Found_Whatever_It_Is_Called()
    {
        var created = await _service.CreateAsync(Input("مرتبط", "Linked"));
        LocalIocManager.RegisterAssemblyByConvention(typeof(RecordsOfSomething).Assembly);

        await Should.ThrowAsync<UserFriendlyException>(() => _service.DeleteAsync(new EntityDto(created.Id)));
    }

    private static CreateSpecialtyDto Input(string nameAr, string nameEn, int sortOrder = 0)
    {
        return new CreateSpecialtyDto { NameAr = nameAr, NameEn = nameEn, SortOrder = sortOrder };
    }

    private class RecordsOfSomething : ISpecialtyUsage
    {
        public Task<bool> IsInUseAsync(int specialtyId)
        {
            return Task.FromResult(true);
        }
    }

    private static ISpecialtyUsage UsageOf(int usedId)
    {
        var usage = Substitute.For<ISpecialtyUsage>();
        usage.IsInUseAsync(usedId).Returns(true);
        return usage;
    }
}
