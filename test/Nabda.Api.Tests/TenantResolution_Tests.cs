using Shouldly;
using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

[Collection(ApiCollection.Name)]
public class TenantResolution_Tests : ApiTestBase
{
    private const string TenantHeader = "Abp-TenantId";
    private const string DefaultTenantId = "1";

    private readonly HttpClient _client;

    public TenantResolution_Tests(ApiFixture api)
        : base(api)
    {
        _client = api.Client;
    }
    [Fact]
    public async Task Anonymous_Request_Should_Not_Choose_A_Tenant()
    {
        foreach (var (name, value) in new[] { (TenantHeader, DefaultTenantId), ("Cookie", $"{TenantHeader}={DefaultTenantId}") })
        {
            var session = await SessionAsync(name, value);

            session.GetProperty("tenant").ValueKind.ShouldBe(JsonValueKind.Null);
        }
    }

    [Fact]
    public async Task Dates_Should_Be_Returned_In_Utc()
    {
        var token = "Bearer " + await LogInAsStaffAsync();

        var session = await SessionAsync("Authorization", token);
        session.GetProperty("application").GetProperty("releaseDate").GetString().ShouldEndWith("Z");

        // Read back from the database, which does not keep the kind
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/services/app/User/GetAll");
        request.Headers.TryAddWithoutValidation("Authorization", token);
        var user = (await ResultAsync(request)).GetProperty("items")[0];
        var created = user.GetProperty("creationTime").GetString();
        created.ShouldEndWith("Z");
        DateTimeOffset.Parse(created).ShouldBe(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5));
    }

    private async Task<string> LogInAsStaffAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/TokenAuth/PortalLogin")
        {
            Content = JsonContent.Create(new { login = "admin", password = ApiFixture.Password })
        };

        return (await ResultAsync(request)).GetProperty("accessToken").GetString();
    }

    private async Task<JsonElement> SessionAsync(string header, string value)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/services/app/Session/GetCurrentLoginInformations");
        request.Headers.TryAddWithoutValidation(header, value);

        return await ResultAsync(request);
    }

    private new async Task<JsonElement> ResultAsync(HttpRequestMessage request)
    {
        using var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("result");
    }
}
