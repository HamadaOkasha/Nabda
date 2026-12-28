using Abp.Authorization;
using Abp.UI;
using Castle.MicroKernel.Registration;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using Nabda.Tests.Branches;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.PublicPages;

public class DoctorPageAppService_Tests : ClinicSetupTestBase
{
    private readonly long _userId;
    private readonly int _doctorId;

    public DoctorPageAppService_Tests()
    {
        LocalIocManager.IocContainer.Register(
            Component.For<PublicSiteAddress>().Instance(new PublicSiteAddress("https://example.test/", "https://portal.test/")));
        (_userId, _doctorId) = AddDoctorWithSlug("first");
        ActAs(_userId, null, _doctorId);
    }

    private IDoctorPageAppService Service => Resolve<IDoctorPageAppService>();

    [Fact]
    public async Task A_Doctor_Should_Get_The_Link_And_Its_Qr_Code()
    {
        var page = await Service.GetAsync();

        page.Url.ShouldBe("https://example.test/ar/doctor/first");
        page.IsPublic.ShouldBeFalse();
        var png = Convert.FromBase64String(page.QrCode);
        png.Skip(1).Take(3).ShouldBe("PNG"u8.ToArray());
        // Wide enough to print
        (png[18] * 256 + png[19]).ShouldBeGreaterThan(600);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("-abc")]
    [InlineData("abc-")]
    [InlineData("a--b")]
    [InlineData("a b c")]
    [InlineData("a/b/c")]
    [InlineData("احمد")]
    [InlineData("abc\n")]
    public async Task A_Link_Should_Be_Simple(string slug)
    {
        if (slug.EndsWith('\n'))
        {
            // White space around it is not a mistake
            (await ChangeAsync(slug)).ShouldBe("abc");
            return;
        }

        await Should.ThrowAsync<Exception>(() => ChangeAsync(slug));
        (await Service.GetAsync()).Slug.ShouldBe("first");
    }

    [Fact]
    public async Task A_Link_Should_Never_Go_To_Another_Doctor()
    {
        (await ChangeAsync("Ahmed-Ali")).ShouldBe("ahmed-ali");
        var (otherUser, other) = AddDoctorWithSlug("other");

        ActAs(otherUser, null, other);
        await Should.ThrowAsync<UserFriendlyException>(() => ChangeAsync("ahmed-ali"));
        await Should.ThrowAsync<UserFriendlyException>(() => ChangeAsync("first")); // Not in use any more

        // The doctor can go back to it
        ActAs(_userId, null, _doctorId);
        (await ChangeAsync("first")).ShouldBe("first");
        UsingDbContext(null, context => context.DoctorSlugs.Count(s => s.DoctorId == _doctorId)).ShouldBe(2);
    }

    [Fact]
    public async Task Links_Of_One_Doctor_Should_Be_Limited()
    {
        for (var i = 1; i < DoctorSlugManager.MaxSlugsPerDoctor; i++)
        {
            await ChangeAsync("link-" + i);
        }

        await Should.ThrowAsync<UserFriendlyException>(() => ChangeAsync("one-more"));
        (await ChangeAsync("link-1")).ShouldBe("link-1");
    }

    [Fact]
    public async Task Receptionists_And_Suspended_Doctors_Should_Not_Change_The_Link()
    {
        SetAccountStatus(_doctorId, AccountStatus.Suspended);
        await Should.ThrowAsync<AbpAuthorizationException>(() => ChangeAsync("abc"));

        ActAs(AddUser(UserType.Receptionist, 1), 1, null);
        await Should.ThrowAsync<AbpAuthorizationException>(() => Service.GetAsync());
        await Should.ThrowAsync<AbpAuthorizationException>(() => ChangeAsync("abc"));
    }

    private async Task<string> ChangeAsync(string slug)
    {
        return (await Service.ChangeSlugAsync(new ChangeSlugInput { Slug = slug })).Slug;
    }

    private (long UserId, int DoctorId) AddDoctorWithSlug(string slug)
    {
        var (userId, doctorId) = AddDoctor(UserType.Applicant, null);
        UsingDbContext(null, context =>
        {
            context.Doctors.Single(d => d.Id == doctorId).Slug = slug;
            context.DoctorSlugs.Add(new DoctorSlug { DoctorId = doctorId, Slug = slug });
        });

        return (userId, doctorId);
    }
}
