using Abp.AspNetCore.Dependency;
using Abp.Dependency;
using Castle.MicroKernel.Registration;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Authorization.Users;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.Notifications;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Nabda.SqlTests;
using Nabda.Web.Host.Startup;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

/// <summary>
/// The real lookup, with a stand-in for accounts without a doctor profile, of any type, so that the token code
/// decides who gets one.
/// </summary>
public class UserIdAsDoctorId : IDoctorIdLookup
{
    public async Task<int?> FindAsync(User user)
    {
        return await IocManager.Instance.Resolve<DoctorIdLookup>().FindAsync(user) ?? (int)user.Id;
    }
}

/// <summary>
/// The real hasher, which can also change the account on another connection while its password is being
/// checked, as a parallel old login does.
/// </summary>
public class ConflictingPasswordHasher : PasswordHasher<User>
{
    public const string Password = "Conflicting-Passw0rd";

    private readonly string _connectionString;

    public static int Conflicts { get; set; }

    public ConflictingPasswordHasher(string connectionString)
    {
        _connectionString = connectionString;
    }

    public override PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword)
    {
        if (providedPassword == Password && Conflicts > 0)
        {
            Conflicts--;
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            using var command = new SqlCommand("UPDATE AbpUsers SET ConcurrencyStamp = NEWID() WHERE Id = @id", connection);
            command.Parameters.AddWithValue("@id", user.Id);
            command.ExecuteNonQuery();
        }

        return base.VerifyHashedPassword(user, hashedPassword, providedPassword);
    }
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
            ["App__PortalOrigins"] = ApiTestBase.PortalOrigin,
            ["App__PatientOrigins"] = ApiTestBase.PatientOrigin,
            // Short, so that the failed logins do not make the tests slow
            ["App__LoginFailureDelayMilliseconds"] = ApiTestBase.FailureDelayMilliseconds.ToString(),
            // Out of the way: the limits have their own tests in Nabda.Web.Host.Tests
            ["RateLimiting__Global__PermitLimit"] = "100000",
            ["RateLimiting__TokenAuth__PermitLimit"] = "100000",
            ["RateLimiting__Refresh__PermitLimit"] = "100000",
            ["RateLimiting__DoctorRegistration__PermitLimit"] = "100000",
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
                .UseStartup<Startup>()
                .ConfigureTestServices(services =>
                    services.AddSingleton<IPasswordHasher<User>>(new ConflictingPasswordHasher(_database.ConnectionString))))
            .UseCastleWindsor(IocManager.Instance.IocContainer)
            .StartAsync();

        // Accounts made by the login tests have no doctor profile: they get their user ID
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
