using Abp.Dependency;
using Abp.AspNetCore.Dependency;
using Castle.MicroKernel.Registration;
using Nabda.Notifications;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Nabda.SqlTests;
using Nabda.Web.Host.Startup;
using Shouldly;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

[Collection(ApiCollection.Name)]
public class TenantResolution_Tests
{
    private const string TenantHeader = "Abp-TenantId";
    private const string DefaultTenantId = "1";

    private readonly HttpClient _client;

    public TenantResolution_Tests(ApiFixture api)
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
    public async Task Login_Should_Still_Find_The_Tenant_By_Its_Header()
    {
        var tenantSession = await SessionAsync("Authorization", "Bearer " + await LogInAsync(DefaultTenantId));
        tenantSession.GetProperty("tenant").GetProperty("tenancyName").GetString().ShouldBe("Default");

        var hostSession = await SessionAsync("Authorization", "Bearer " + await LogInAsync(null));
        hostSession.GetProperty("tenant").ValueKind.ShouldBe(JsonValueKind.Null);
        hostSession.GetProperty("user").ValueKind.ShouldBe(JsonValueKind.Object);
    }

    [Fact]
    public async Task Dates_Should_Be_Returned_In_Utc()
    {
        var token = "Bearer " + await LogInAsync(null);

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

    private async Task<string> LogInAsync(string tenantId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/TokenAuth/Authenticate")
        {
            Content = JsonContent.Create(new { userNameOrEmailAddress = "admin", password = ApiFixture.Password })
        };

        if (tenantId != null)
        {
            request.Headers.Add(TenantHeader, tenantId);
        }

        return (await ResultAsync(request)).GetProperty("accessToken").GetString();
    }

    private async Task<JsonElement> SessionAsync(string header, string value)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/services/app/Session/GetCurrentLoginInformations");
        request.Headers.TryAddWithoutValidation(header, value);

        return await ResultAsync(request);
    }

    private async Task<JsonElement> ResultAsync(HttpRequestMessage request)
    {
        using var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("result");
    }
}

[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "API";
}

public class CapturingSender : INotificationSender
{
    public const string Name = "Capturing";

    private readonly ConcurrentQueue<string> _messages;

    public CapturingSender(ConcurrentQueue<string> messages)
    {
        _messages = messages;
    }

    public NotificationChannel Channel => NotificationChannel.Sms;

    public string Provider => Name;

    public void EnsureConfigured()
    {
    }

    public Task<SendResult> SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        _messages.Enqueue(message.Body);
        return Task.FromResult(new SendResult(null, null));
    }
}

/// <summary>
/// The real API on its own throwaway database, seeded by its startup. Started once: ABP registers in a static container.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string Password = "Test-only-Passw0rd";

    private readonly SqlTestDatabase _database = new();
    private readonly string _files = Path.Combine(Path.GetTempPath(), "NabdaTests_" + Guid.NewGuid().ToString("N"));
    private IHost _host;

    public HttpClient Client { get; private set; }

    public string ConnectionString => _database.ConnectionString;

    /// <summary>The texts of the messages "sent" by SMS.</summary>
    public ConcurrentQueue<string> Messages { get; } = new();

    public async Task InitializeAsync()
    {
        try
        {
            await StartAsync();
        }
        catch
        {
            // xunit does not call DisposeAsync when setup fails.
            await DisposeAsync();
            throw;
        }
    }

    private async Task StartAsync()
    {
        await _database.CreateAsync();

        var settings = new Dictionary<string, string>
        {
            ["ConnectionStrings__Default"] = _database.ConnectionString,
            ["Authentication__JwtBearer__SecurityKey"] = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            ["Encryption__PassPhrase"] = Guid.NewGuid().ToString("N"),
            ["App__InitialAdminPassword"] = Password,
            ["App__HttpsRedirection"] = "false",
            ["FileStorage__RootPath"] = _files,
            ["Notifications__Sms__Provider"] = CapturingSender.Name,
            ["Notifications__Email__Provider"] = "Disabled"
        };

        // The host reads its configuration from the environment, over appsettings.json
        foreach (var setting in settings)
        {
            Environment.SetEnvironmentVariable(setting.Key, setting.Value);
        }

        IocManager.Instance.IocContainer.Register(
            Component.For<INotificationSender, CapturingSender>().ImplementedBy<CapturingSender>()
                .DependsOn(Dependency.OnValue<ConcurrentQueue<string>>(Messages)));

        _host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .UseEnvironment(Environments.Production)
                .UseContentRoot(Path.Combine(SolutionDirectory(), "src", "Nabda.Web.Host"))
                .UseStartup<Startup>())
            .UseCastleWindsor(IocManager.Instance.IocContainer)
            .StartAsync();

        Client = _host.GetTestClient();
        Client.BaseAddress = new Uri("https://localhost");
    }

    public async Task DisposeAsync()
    {
        _host?.Dispose();
        await _database.DropAsync();

        if (Directory.Exists(_files))
        {
            Directory.Delete(_files, true);
        }
    }

    private static string SolutionDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (!File.Exists(Path.Combine(directory.FullName, "Nabda.sln")))
        {
            directory = directory.Parent;
        }

        return directory.FullName;
    }
}
