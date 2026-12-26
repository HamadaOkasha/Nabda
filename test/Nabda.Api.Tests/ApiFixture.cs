using Abp.AspNetCore.Dependency;
using Abp.Dependency;
using Castle.MicroKernel.Registration;
using Nabda.Authorization.Users;
using Nabda.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Nabda.SqlTests;
using Nabda.Web.Host.Startup;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

/// <summary>Stands in for the doctor profiles, for any account type, so that the token code decides who gets one.</summary>
public class UserIdAsDoctorId : IDoctorIdLookup
{
    public Task<int?> FindAsync(User user) => Task.FromResult<int?>((int)user.Id);
}

/// <summary>One API for all test classes: ABP registers in a static container, so it can start only once.</summary>
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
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

    public IServiceProvider Services => _host.Services;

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
            // Out of the way: the limits have their own tests in Nabda.Web.Host.Tests
            ["RateLimiting__Global__PermitLimit"] = "100000",
            ["RateLimiting__TokenAuth__PermitLimit"] = "100000",
            ["RateLimiting__Refresh__PermitLimit"] = "100000",
            ["FileStorage__RootPath"] = _files
        };

        // The host reads its configuration from the environment, over appsettings.json
        foreach (var setting in settings)
        {
            Environment.SetEnvironmentVariable(setting.Key, setting.Value);
        }

        _host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .UseEnvironment(Environments.Production)
                .UseContentRoot(Path.Combine(SolutionDirectory(), "src", "Nabda.Web.Host"))
                .UseStartup<Startup>())
            .UseCastleWindsor(IocManager.Instance.IocContainer)
            .StartAsync();

        // There are no doctor profiles yet: every account that may have one gets its user ID
        IocManager.Instance.IocContainer.Register(
            Component.For<IDoctorIdLookup>().ImplementedBy<UserIdAsDoctorId>().LifestyleTransient().IsDefault());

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
