using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Nabda.Geography;
using Shouldly;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

/// <summary>What a doctor's page may show. Its life from registration on is in <see cref="ClinicActivation_Tests"/>.</summary>
[Collection(ApiCollection.Name)]
public class PublicDoctorPage_Tests : ApiTestBase
{
    private const string Hostile = "</script><script>alert(1)</script><b x='\"&";

    public PublicDoctorPage_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Fact]
    public async Task A_Page_Should_Never_Show_What_Belongs_To_Another_Doctor()
    {
        // Neither has paid, so nothing but the owner tells their rows apart
        var first = await PublishAsync("branch-of-first", "service-of-first", "09:10");
        var second = await PublishAsync("branch-of-second", "service-of-second", "08:20");

        var page = await PageAsync("/en/doctor/" + first.Slug);
        page.ShouldContain("branch-of-first");
        page.ShouldContain("service-of-first");
        page.ShouldContain("9:10 am");
        page.ShouldNotContain("of-second");
        page.ShouldNotContain("8:20 am");

        page = await PageAsync("/en/doctor/" + second.Slug);
        page.ShouldContain("branch-of-second");
        page.ShouldNotContain("of-first");
    }

    [Fact]
    public async Task What_A_Doctor_Writes_Should_Stay_Text()
    {
        var doctor = await PublishAsync("b" + Hostile, "s" + Hostile, "09:10");
        await ExecuteAsync("UPDATE Doctors SET FullName = @p, Bio = @p, Qualifications = @p WHERE Id = @id", doctor.Id, Hostile);

        var page = await PageAsync("/en/doctor/" + doctor.Slug);

        // The one script element is the data for search engines
        page.Split("<script").Length.ShouldBe(2);
        page.ShouldNotContain("<b x=");
        var json = page.Split("<script type=\"application/ld+json\">")[1].Split("</script>")[0];
        var data = JsonDocument.Parse(json).RootElement;
        data.GetProperty("name").GetString().ShouldBe(Hostile);
        data.GetProperty("location")[0].GetProperty("name").GetString().ShouldBe("b" + Hostile);
        // There is no photo, so none is claimed
        data.TryGetProperty("image", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task A_Hidden_Doctor_Should_Have_No_Page()
    {
        var doctor = await PublishAsync("b", "s", "09:10");
        (await Api.Client.GetStringAsync("/sitemap.xml")).ShouldContain(doctor.Slug);
        (await PageAsync("/en/doctor/" + doctor.Slug)).ShouldContain("not subscribed to Nabda");

        await ExecuteAsync("UPDATE Doctors SET HiddenAt = SYSUTCDATETIME(), HiddenReason = @p WHERE Id = @id", doctor.Id, "r");

        (await Api.Client.GetAsync("/en/doctor/" + doctor.Slug)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Api.Client.GetStringAsync("/sitemap.xml")).ShouldNotContain(doctor.Slug);
    }

    private async Task<string> PageAsync(string path)
    {
        var response = await Api.Client.GetAsync(path);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, path);

        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>A doctor whose licence has been accepted, with one branch, service and session.</summary>
    private async Task<(int Id, string Slug)> PublishAsync(string branch, string service, string startTime)
    {
        var (userId, token) = await CreateDoctorAsync();
        var geoUnitId = await InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<GeoUnit>>().GetAll()
            .Where(u => u.Level == GeoLevel.Markaz && u.IsActive).Select(u => u.Id).FirstAsync());
        var branchId = await CallAsync(token, "Branch/Create", new { name = branch, address = "a", geoUnitId });
        await CallAsync(token, "Branch/Publish", new { id = branchId });
        var serviceId = await CallAsync(token, "Service/Create",
            new { nameAr = service, nameEn = service, type = 1, price = 200, durationMinutes = 15 });
        await CallAsync(token, "Service/SetBranches", new { id = serviceId, branchIds = new[] { branchId } });
        await CallAsync(token, "ScheduleSession/Create", new
        {
            branchId, dayOfWeek = 6, startTime, endTime = "21:30", mode = 0, slotMinutes = 15, onlineBookingEnabled = true,
            validFrom = "2026-01-01", breaks = Array.Empty<object>(), serviceIds = Array.Empty<int>()
        });

        return await InUnitOfWorkAsync(async services =>
        {
            var doctor = await services.GetRequiredService<IRepository<Nabda.Doctors.Doctor>>().SingleAsync(d => d.UserId == userId);
            await ExecuteAsync("UPDATE DoctorApplications SET Status = CAST(@p AS tinyint) WHERE DoctorId = @id", doctor.Id, "4");
            return (doctor.Id, doctor.Slug);
        });
    }

    private async Task<int> CallAsync(string token, string method, object body)
    {
        var result = await ResultAsync(await SendAsync(
            HttpMethod.Post, "/api/services/app/" + method, token, JsonContent.Create(body)));

        return result.ValueKind == JsonValueKind.Object && result.TryGetProperty("id", out var id) ? id.GetInt32() : 0;
    }

    /// <summary>What no screen can do yet, or what would need a whole review first.</summary>
    private async Task ExecuteAsync(string sql, int id, string value)
    {
        await using var connection = new SqlConnection(Api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@p", value);
        (await command.ExecuteNonQueryAsync()).ShouldBeGreaterThan(0);
    }
}
