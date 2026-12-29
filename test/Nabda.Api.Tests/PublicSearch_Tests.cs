using Abp.Domain.Repositories;
using Abp.Runtime.Caching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Geography;
using Nabda.PublicPages;
using Nabda.Specialties;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

/// <summary>Finding a doctor on the public site: the search, and the lists by specialty and place.</summary>
[Collection(ApiCollection.Name)]
public class PublicSearch_Tests : PublishedDoctorTestBase
{
    public PublicSearch_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Fact]
    public async Task A_Doctor_Is_Found_By_Name_Specialty_And_Place_In_Any_Spelling()
    {
        var specialty = await CreateSpecialtyAsync();
        var place = await CreatePlaceAsync();
        var doctor = await PublishAsync("أحمد عبد الرحمن " + specialty.Tag, specialty.Id, place.AreaId);

        foreach (var text in new[]
        {
            "احمد " + specialty.Tag,
            "د. أحمد عبدالرحمن " + specialty.Tag,
            "أَحْمَد " + specialty.Tag,
            "دكتور ال" + specialty.Tag + " في " + place.AreaName,
            specialty.NameEn.ToUpperInvariant() + " doctor in " + place.MarkazNameEn,
            specialty.Tag + " " + place.GovernorateName
        })
        {
            (await SearchAsync(text)).ShouldContain(doctor.Slug, Case.Sensitive, text);
        }

        (await SearchAsync("محمود " + specialty.Tag)).ShouldContain("No doctor matches your search");
        // Characters with a meaning in SQL are plain characters
        (await SearchAsync(specialty.Tag + " %")).ShouldContain(doctor.Slug);
        (await SearchAsync("x_' OR 1=1 --")).ShouldNotContain(doctor.Slug);
    }

    [Fact]
    public async Task The_Filters_Work_Together_And_Know_The_Places_Above_A_Branch()
    {
        var specialty = await CreateSpecialtyAsync();
        var other = await CreateSpecialtyAsync();
        var place = await CreatePlaceAsync();
        var doctor = await PublishAsync("n", specialty.Id, place.AreaId);

        foreach (var id in new[] { place.AreaId, place.MarkazId, place.GovernorateId })
        {
            (await PageAsync($"/en/doctors?specialty={specialty.Id}&place={id}")).ShouldContain(doctor.Slug);
        }

        (await PageAsync($"/en/doctors?specialty={other.Id}&place={place.AreaId}")).ShouldNotContain(doctor.Slug);
        (await PageAsync($"/en/doctors?specialty={specialty.Id}&place={(await CreatePlaceAsync()).MarkazId}"))
            .ShouldNotContain(doctor.Slug);
    }

    [Fact]
    public async Task Only_Doctors_With_A_Page_Are_Found()
    {
        var specialty = await CreateSpecialtyAsync();
        var place = await CreatePlaceAsync();
        var doctor = await PublishAsync("n", specialty.Id, place.AreaId);
        var list = $"/en/specialty/{specialty.Slug}/{place.MarkazSlug}";
        (await PageAsync(list)).ShouldContain(doctor.Slug);

        await ExecuteAsync("UPDATE Doctors SET HiddenAt = SYSUTCDATETIME(), HiddenReason = @p WHERE Id = @id", doctor.Id, "r");

        (await SearchAsync(specialty.Tag)).ShouldNotContain(doctor.Slug);
        (await PageAsync(list)).ShouldNotContain(doctor.Slug);
        // And the choices no longer offer what has no doctors
        await ClearDirectoryAsync();
        (await PageAsync("/en")).ShouldNotContain(specialty.NameEn);
    }

    [Fact]
    public async Task A_List_Is_Paged_And_Each_Page_Has_Its_Own_Address()
    {
        var specialty = await CreateSpecialtyAsync();
        var place = await CreatePlaceAsync();
        var first = await PublishAsync("aa", specialty.Id, place.AreaId);
        var last = await PublishAsync("zz", specialty.Id, place.AreaId);
        await CopyDoctorAsync(first.Id, 9);
        var path = $"/en/specialty/{specialty.Slug}/{place.MarkazSlug}";

        var page = await PageAsync(path);
        page.ShouldContain(first.Slug);
        page.ShouldNotContain(last.Slug);
        page.ShouldContain($"rel=\"next\" href=\"{path}?p=2\"");
        page.ShouldNotContain("rel=\"prev\"");

        page = await PageAsync(path + "?p=2");
        page.ShouldContain(last.Slug);
        page.ShouldNotContain(first.Slug + "\"");
        page.ShouldContain($"rel=\"prev\" href=\"{path}\"");
        page.ShouldContain($"<link rel=\"canonical\" href=\"https://nabda.example.test{path}?p=2\" />");

        page = await PageAsync($"/en/doctors?q={specialty.Tag}&p=2");
        page.ShouldContain(last.Slug);

        foreach (var number in new[] { "3", "0", "-1", "x", "99999999999" })
        {
            (await Api.Client.GetAsync(path + "?p=" + number)).StatusCode.ShouldBe(HttpStatusCode.NotFound, number);
            (await Api.Client.GetAsync($"/en/doctors?q={specialty.Tag}&p={number}")).StatusCode
                .ShouldBe(HttpStatusCode.NotFound, number);
        }
    }

    [Fact]
    public async Task Search_Engines_Get_A_List_Only_With_Enough_Doctors()
    {
        var specialty = await CreateSpecialtyAsync();
        var place = await CreatePlaceAsync();
        var paths = new[] { $"/en/specialty/{specialty.Slug}", $"/en/specialty/{specialty.Slug}/{place.MarkazSlug}" };
        await PublishAsync("n1", specialty.Id, place.AreaId);
        await PublishAsync("n2", specialty.Id, place.AreaId);
        await ClearDirectoryAsync();

        var sitemap = await PageAsync("/sitemap.xml");
        foreach (var path in paths)
        {
            (await PageAsync(path)).ShouldContain("content=\"noindex\"");
            sitemap.ShouldNotContain(path);
        }

        await PublishAsync("n3", specialty.Id, place.AreaId);
        await ClearDirectoryAsync();

        sitemap = await PageAsync("/sitemap.xml");
        sitemap.ShouldContain("/en/doctors</loc>");
        foreach (var path in paths)
        {
            var page = await PageAsync(path);
            page.ShouldNotContain("noindex");
            page.ShouldContain($"<link rel=\"canonical\" href=\"https://nabda.example.test{path}\" />");
            page.ShouldContain("\"@type\":\"ItemList\"");
            page.ShouldNotContain("[Public");
            sitemap.ShouldContain(path + "</loc>");
        }

        (await PageAsync(paths[1])).ShouldContain($"<h1>{specialty.NameEn} doctors in {place.MarkazNameEn}</h1>");
        (await PageAsync("/en/doctors")).ShouldNotContain("noindex");
        (await SearchAsync(specialty.Tag)).ShouldContain("content=\"noindex\"");
    }

    [Fact]
    public async Task An_Old_Or_Wrong_List_Address_Is_Redirected_Or_Not_Found()
    {
        var specialty = await CreateSpecialtyAsync();
        var place = await CreatePlaceAsync();

        var response = await Api.Client.GetAsync($"/en/specialty/old-name-{specialty.Id}/{place.MarkazId}");
        response.StatusCode.ShouldBe(HttpStatusCode.MovedPermanently);
        response.Headers.Location.ToString().ShouldBe($"/en/specialty/{specialty.Slug}/{place.MarkazSlug}");

        foreach (var path in new[]
        {
            "nothing", "x-999999", specialty.Slug + "/nothing", $"{specialty.Slug}/x-{place.GovernorateId}", "x-99999999999"
        })
        {
            (await Api.Client.GetAsync("/en/specialty/" + path)).StatusCode.ShouldBe(HttpStatusCode.NotFound, path);
        }
    }

    [Fact]
    public async Task What_A_Visitor_Writes_Stays_Text()
    {
        const string hostile = "\"><script>alert(1)</script>";

        var page = await SearchAsync(hostile);

        page.ShouldNotContain("<script>alert");
        page.ShouldContain("value=\"&quot;&gt;&lt;script&gt;");
        (await SearchAsync(new string('a', 5000))).ShouldContain("No doctor matches your search");
    }

    [Fact]
    public async Task The_Home_Page_Leads_To_The_Specialties()
    {
        var specialty = await CreateSpecialtyAsync();
        await PublishAsync("n", specialty.Id, (await CreatePlaceAsync()).AreaId);
        await ClearDirectoryAsync();

        (await PageAsync("/en")).ShouldMatch($"href=\"/en/specialty/{specialty.Slug}\">\\s*<strong>{Regex.Escape(specialty.NameEn)}</strong>\\s*<span>Doctors: 1</span>");
        var arabic = await PageAsync("/ar");
        arabic.ShouldMatch($"href=\"/ar/specialty/{specialty.Slug}\">\\s*<strong>{Regex.Escape(specialty.NameAr)}</strong>\\s*<span>عدد الأطباء: 1</span>");
        arabic.ShouldContain("action=\"/ar/doctors\"");
        arabic.ShouldNotContain("[Public");
    }

    private Task<string> SearchAsync(string text)
    {
        return PageAsync("/en/doctors?q=" + Uri.EscapeDataString(text));
    }

    private Task ClearDirectoryAsync()
    {
        return Api.Services.GetRequiredService<ICacheManager>().GetCache(PublicDirectoryAppService.CacheName).ClearAsync();
    }

    private async Task<(int Id, string Slug)> PublishAsync(string name, int specialtyId, int geoUnitId)
    {
        var doctor = await PublishAsync("b", "s", "09:10", geoUnitId);
        await ExecuteAsync("UPDATE Doctors SET FullName = @p WHERE Id = @id", doctor.Id, name);
        await ExecuteAsync("UPDATE Doctors SET NormalizedName = @p WHERE Id = @id", doctor.Id, Nabda.Text.ArabicText.Normalize(name));
        await ExecuteAsync("UPDATE Doctors SET SpecialtyId = CAST(@p AS int) WHERE Id = @id", doctor.Id, specialtyId.ToString());
        return doctor;
    }

    /// <summary>Doctors like this one, who come right after them in a list.</summary>
    private async Task CopyDoctorAsync(int id, int count)
    {
        var (specialtyId, geoUnitId) = await InUnitOfWorkAsync(async services =>
        {
            var places = await services.GetRequiredService<PublicDoctorFinder>().GetPlacesAsync();
            var place = places.Single(p => p.DoctorId == id);
            return (place.SpecialtyId, place.GeoUnitId);
        });
        for (var i = 0; i < count; i++)
        {
            await PublishAsync("ab", specialtyId, geoUnitId);
        }
    }

    /// <summary>Letters that no other test uses, in both alphabets.</summary>
    private static string NewTag()
    {
        return new string(Guid.NewGuid().ToString("N").Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))).ToArray());
    }

    private Task<(int Id, string Tag, string NameAr, string NameEn, string Slug)> CreateSpecialtyAsync()
    {
        var tag = NewTag();
        return InUnitOfWorkAsync(async services =>
        {
            var specialty = await services.GetRequiredService<SpecialtyManager>().CreateAsync("تخصص " + tag, tag, 0);
            await services.GetRequiredService<Abp.Domain.Uow.IUnitOfWorkManager>().Current.SaveChangesAsync();
            return (specialty.Id, tag, specialty.NameAr, tag, tag + "-" + specialty.Id);
        });
    }

    private Task<TestPlace> CreatePlaceAsync()
    {
        return InUnitOfWorkAsync(async services =>
        {
            var units = services.GetRequiredService<IRepository<GeoUnit>>();
            var parentId = await units.GetAll().Where(u => u.Level == GeoLevel.Country).Select(u => u.Id).FirstAsync();
            var created = new Dictionary<GeoLevel, GeoUnit>();
            foreach (var level in new[] { GeoLevel.Governorate, GeoLevel.Markaz, GeoLevel.City, GeoLevel.Area })
            {
                var tag = NewTag();
                parentId = await units.InsertAndGetIdAsync(created[level] = new GeoUnit
                {
                    ParentId = parentId, Level = level, NameAr = "م" + tag, NameEn = tag, NormalizedName = "م" + tag
                });
            }

            var markaz = created[GeoLevel.Markaz];
            return new TestPlace(
                created[GeoLevel.Area].Id, created[GeoLevel.Area].NameAr,
                markaz.Id, markaz.NameEn, markaz.NameEn + "-" + markaz.Id,
                created[GeoLevel.Governorate].Id, created[GeoLevel.Governorate].NameAr);
        });
    }

    private record TestPlace(
        int AreaId, string AreaName, int MarkazId, string MarkazNameEn, string MarkazSlug, int GovernorateId, string GovernorateName);
}
