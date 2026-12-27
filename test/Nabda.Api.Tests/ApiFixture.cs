using Abp.AspNetCore.Dependency;
using Abp.Configuration;
using Abp.Dependency;
using Abp.Domain.Uow;
using Nabda.Authentication;
using Nabda.Configuration;
using Nabda.Notifications;
using Castle.MicroKernel.Registration;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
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

/// <summary>The real guard, unless a test allows codes: outside Development it refuses them all.</summary>
public class SwitchablePasswordResetGuard : IPasswordResetGuard
{
    private readonly DevelopmentOnlyPasswordResetGuard _real;

    public SwitchablePasswordResetGuard(IWebHostEnvironment environment)
    {
        _real = new DevelopmentOnlyPasswordResetGuard(environment);
    }

    public bool AllowAll { get; set; } = true;

    public Task<bool> AllowsAsync(string captchaToken)
    {
        return AllowAll ? Task.FromResult(true) : _real.AllowsAsync(captchaToken);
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
            ["FileStorage__RootPath"] = _files,
            ["RateLimiting__PasswordReset__PermitLimit"] = "100000",
            ["Notifications__Sms__Provider"] = "Scripted",
            ["Notifications__Email__Provider"] = "Disabled",
            ["Notifications__WhatsApp__Provider"] = "Disabled"
        };

        // The host reads its configuration from the environment, over appsettings.json
        foreach (var setting in settings)
        {
            Environment.SetEnvironmentVariable(setting.Key, setting.Value);
        }

        // Registered before the start, which checks that the configured SMS provider exists
        IocManager.Instance.IocContainer.Register(
            Component.For<SmsScript>().LifestyleSingleton(),
            Component.For<INotificationSender, ScriptedSmsSender>().ImplementedBy<ScriptedSmsSender>(),
            // Disabled above: the WhatsApp tests turn it on
            Component.For<WhatsAppScript>().LifestyleSingleton(),
            Component.For<INotificationSender, ScriptedWhatsAppSender>().ImplementedBy<ScriptedWhatsAppSender>());

        _host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .UseEnvironment(Environments.Production)
                .UseContentRoot(Path.Combine(SolutionDirectory(), "src", "Nabda.Web.Host"))
                .UseStartup<Startup>()
                .ConfigureTestServices(services =>
                {
                    services.AddSingleton<IPasswordHasher<User>>(new ConflictingPasswordHasher(_database.ConnectionString));
                    services.AddSingleton<IPasswordResetGuard, SwitchablePasswordResetGuard>();
                }))
            .UseCastleWindsor(IocManager.Instance.IocContainer)
            .StartAsync();

        // There are no doctor profiles yet: every account that may have one gets its user ID
        IocManager.Instance.IocContainer.Register(
            Component.For<IDoctorIdLookup>().ImplementedBy<UserIdAsDoctorId>().LifestyleTransient().IsDefault());

        await RaiseCodeLimitsAsync();

        Client = _host.GetTestClient();
        Client.BaseAddress = new Uri("https://localhost");
    }

    /// <summary>All requests come from one address, and the limits have their own tests in Nabda.SqlTests.</summary>
    private async Task RaiseCodeLimitsAsync()
    {
        using var scope = Services.CreateScope();
        using var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin();
        var settings = scope.ServiceProvider.GetRequiredService<ISettingManager>();

        foreach (var name in new[]
                 {
                     AppSettingNames.OtpPerIpPerMinute, AppSettingNames.OtpPerIpPerHour,
                     AppSettingNames.OtpPlatformPerHour, AppSettingNames.OtpPlatformPerDay
                 })
        {
            await settings.ChangeSettingForApplicationAsync(name, "100000");
        }

        await unitOfWork.CompleteAsync();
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
