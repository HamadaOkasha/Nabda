using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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

/// <summary>A doctor's setup as the portal sends it: dates and times go through JSON and addresses unchanged.</summary>
[Collection(ApiCollection.Name)]
public class ClinicSetup_Tests : ApiTestBase
{
    private const string Services = "/api/services/app/";

    public ClinicSetup_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Fact]
    public async Task A_Doctor_Should_Set_Up_A_Schedule_And_See_Its_Times()
    {
        var token = (await CreateDoctorAsync()).Token;
        var geoUnitId = await InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<GeoUnit>>().GetAll()
            .Where(u => u.Level == GeoLevel.Markaz && u.IsActive).Select(u => u.Id).FirstAsync());
        var branchId = await CreateAsync(token, "Branch", new { name = "b", address = "a", geoUnitId });
        await ResultAsync(await SendAsync(HttpMethod.Post, Services + "Branch/Publish", token, JsonContent.Create(new { id = branchId })));
        var serviceId = await CreateAsync(token, "Service", new { nameAr = "كشف", type = 1, price = 200, durationMinutes = 15 });
        await ResultAsync(await SendAsync(HttpMethod.Post, Services + "Service/SetBranches", token,
            JsonContent.Create(new { id = serviceId, branchIds = new[] { branchId } })));

        // The day and month would change places if a culture had a say
        var date = new DateOnly(DateTime.UtcNow.Year + 1, 3, 4);
        var session = await ResultAsync(await SendAsync(HttpMethod.Post, Services + "ScheduleSession/Create", token, JsonContent.Create(new
        {
            branchId, dayOfWeek = (int)date.DayOfWeek, startTime = "20:30:00", endTime = "01:00:00", slotMinutes = 30,
            onlineBookingEnabled = true, validFrom = date.ToString("yyyy-MM-dd"), validTo = date.ToString("yyyy-MM-dd"),
            breaks = new[] { new { startTime = "22:00:00", endTime = "23:30:00" } }, serviceIds = Array.Empty<int>()
        })));
        session.GetProperty("startTime").GetString().ShouldBe("20:30:00");
        session.GetProperty("endTime").GetString().ShouldBe("01:00:00");
        session.GetProperty("validFrom").GetString().ShouldBe(date.ToString("yyyy-MM-dd"));
        session.GetProperty("breaks")[0].GetProperty("startTime").GetString().ShouldBe("22:00:00");

        var availability = await ResultAsync(await SendAsync(HttpMethod.Get,
            $"{Services}Availability/Get?branchId={branchId}&serviceId={serviceId}" +
            $"&from={date:yyyy-MM-dd}&to={date.AddDays(1):yyyy-MM-dd}&channel=1", token));
        // Not paid yet, so only a preview
        availability.GetProperty("notBookableReason").ValueKind.ShouldBe(JsonValueKind.Number);
        availability.GetProperty("slots").EnumerateArray().Select(s =>
                s.GetProperty("date").GetString() + " " + s.GetProperty("startTime").GetString())
            .ShouldBe(new[] { "20:30:00", "21:00:00", "21:30:00", "23:30:00" }.Select(t => $"{date:yyyy-MM-dd} {t}")
                .Concat(new[] { "00:00:00", "00:30:00" }.Select(t => $"{date.AddDays(1):yyyy-MM-dd} {t}")));

        (await SendAsync(HttpMethod.Get, $"{Services}Availability/Get?branchId={branchId}&serviceId={serviceId}" +
            "&from=2030-01-01&to=2030-01-02", (await CreateDoctorAsync()).Token)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, $"{Services}Availability/Get?branchId={branchId}&serviceId={serviceId}" +
            "&from=2030-01-01&to=2030-01-02", null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static async Task<int> IdAsync(HttpResponseMessage response)
    {
        return (await ResultAsync(response)).GetProperty("id").GetInt32();
    }

    private async Task<int> CreateAsync(string token, string service, object body)
    {
        return await IdAsync(await SendAsync(HttpMethod.Post, $"{Services}{service}/Create", token, JsonContent.Create(body)));
    }
}
