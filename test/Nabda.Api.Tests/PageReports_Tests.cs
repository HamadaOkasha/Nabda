using Abp.Domain.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nabda.PublicPages;
using Shouldly;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

/// <summary>What visitors report about a page, and what an employee does with it.</summary>
[Collection(ApiCollection.Name)]
public class PageReports_Tests : PublishedDoctorTestBase
{
    private const string Services = "/api/services/app/PageReport/";

    public PageReports_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Fact]
    public async Task A_Report_Reaches_The_Employees_Until_They_Close_It()
    {
        var doctor = await PublishAsync("b", "s", "09:10");
        (await PageAsync("/en/doctor/" + doctor.Slug)).ShouldContain($"href=\"/en/report/{doctor.Slug}\" rel=\"nofollow\"");

        await new GuestVisitor(Api).ReportAsync(doctor.Slug, "<b>not me</b>");

        var staff = await TokenAsync(await PortalLoginAsync("admin"));
        var reported = (await FindAsync(staff, doctor.Id)).Value;
        reported.GetProperty("pageAddress").GetString().ShouldBe("https://nabda.example.test/ar/doctor/" + doctor.Slug);
        var report = reported.GetProperty("reports").EnumerateArray().ShouldHaveSingleItem();
        report.GetProperty("reason").GetInt32().ShouldBe((int)PageReportReason.NotTheDoctor);
        report.GetProperty("details").GetString().ShouldBe("<b>not me</b>");

        // Another one comes while the employee reads the first
        await AddAsync(doctor.Slug);
        await CloseAsync(staff, doctor.Id, reported.GetProperty("lastReportId").GetInt64());
        reported = (await FindAsync(staff, doctor.Id)).Value;
        reported.GetProperty("reports").GetArrayLength().ShouldBe(1);
        await CloseAsync(staff, doctor.Id, reported.GetProperty("lastReportId").GetInt64());
        (await FindAsync(staff, doctor.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task A_Flood_Should_Not_Fill_The_Table()
    {
        var doctor = await PublishAsync("b", "s", "09:10");

        for (var i = 0; i < PageReportManager.MaxOpenPerDoctor + 3; i++)
        {
            (await AddAsync(doctor.Slug)).ShouldBeTrue();
        }

        (await InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<PageReport, long>>().GetAll()
            .CountAsync(r => r.DoctorId == doctor.Id))).ShouldBe(PageReportManager.MaxOpenPerDoctor);
        (await AddAsync("no-such-doctor")).ShouldBeFalse();
        (await Api.Client.GetAsync("/en/report/no-such-doctor")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Doctors_Should_Not_See_Or_Close_Reports()
    {
        var (_, doctorToken) = await CreateDoctorAsync();

        foreach (var token in new[] { doctorToken, null })
        {
            var expected = token == null ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden;
            (await SendAsync(HttpMethod.Get, Services + "GetAll", token)).StatusCode.ShouldBe(expected);
            (await SendAsync(HttpMethod.Post, Services + "Close", token, JsonContent.Create(new { doctorId = 1, lastReportId = 1 })))
                .StatusCode.ShouldBe(expected);
        }
    }

    [Theory]
    [InlineData("/report/x", ApiFixture.PageReportLimit, "203.0.113.77")]
    [InlineData("/account/login", ApiFixture.PatientAccountLimit, "203.0.113.78")]
    public async Task Forms_Have_A_Low_Limit_Per_Address(string path, int limit, string ip)
    {
        async Task<int> SendAsync(string method, string address) => (await Api.Server.SendAsync(context =>
        {
            context.Request.Method = method;
            context.Request.Scheme = "https";
            context.Request.Host = new HostString("localhost");
            context.Request.Path = address;
            context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        })).Response.StatusCode;

        for (var i = 0; i < limit; i++)
        {
            (await SendAsync("POST", "/en" + path)).ShouldBe(400); // Not from the form
        }

        (await SendAsync("POST", "/AR" + path.ToUpperInvariant())).ShouldBe(429);
        (await SendAsync("GET", "/en")).ShouldBe(200);
    }

    private Task<bool> AddAsync(string slug)
    {
        return InUnitOfWorkAsync(services =>
            services.GetRequiredService<PageReportManager>().AddAsync(slug, PageReportReason.WrongDetails, null));
    }

    private async Task<JsonElement?> FindAsync(string token, int doctorId)
    {
        var result = await ResultAsync(await SendAsync(HttpMethod.Get, Services + "GetAll?MaxResultCount=100", token));
        var found = result.GetProperty("items").EnumerateArray().Where(d => d.GetProperty("doctorId").GetInt32() == doctorId).ToList();
        return found.Count == 0 ? null : found.Single();
    }

    private async Task CloseAsync(string token, int doctorId, long lastReportId)
    {
        (await SendAsync(HttpMethod.Post, Services + "Close", token, JsonContent.Create(new { doctorId, lastReportId })))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
