using Abp.Domain.Repositories;
using Microsoft.Data.SqlClient;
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

namespace Nabda.Api.Tests;

/// <summary>For tests of the public site, which need doctors who have a page.</summary>
public abstract class PublishedDoctorTestBase : ApiTestBase
{
    protected PublishedDoctorTestBase(ApiFixture api)
        : base(api)
    {
    }

    protected async Task<string> PageAsync(string path)
    {
        var response = await Api.Client.GetAsync(path);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, path);

        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>A doctor whose licence has been accepted, with one branch, service and session.</summary>
    protected async Task<(int Id, string Slug)> PublishAsync(string branch, string service, string startTime, int? geoUnitId = null)
    {
        var (userId, token) = await CreateDoctorAsync();
        geoUnitId ??= await InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<GeoUnit>>().GetAll()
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
    protected async Task ExecuteAsync(string sql, int id, string value)
    {
        await using var connection = new SqlConnection(Api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@p", value);
        (await command.ExecuteNonQueryAsync()).ShouldBeGreaterThan(0);
    }
}
