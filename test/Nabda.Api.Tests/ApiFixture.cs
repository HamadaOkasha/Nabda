using Nabda.Captcha;
using Abp.AspNetCore.Dependency;
using Abp.Configuration;
using Abp.Dependency;
using Abp.Domain.Uow;
using Nabda.Authentication;
using Nabda.Configuration;
using Nabda.Notifications;
using Abp.Runtime.Session;
using Castle.MicroKernel.Registration;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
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

/// <summary>
/// Watches the public pages: says who a page saw as signed in, and fails a page whose query asks for it.
/// </summary>
public class PublicPageProbe : IPageFilter
{
    public const string UserHeader = "X-Test-User";

    public const string FailureSecret = "secret-failure-detail";

    public void OnPageHandlerSelected(PageHandlerSelectedContext context)
    {
    }

    public void OnPageHandlerExecuting(PageHandlerExecutingContext context)
    {
        var session = context.HttpContext.RequestServices.GetRequiredService<IAbpSession>();
        context.HttpContext.Response.Headers[UserHeader] =
            context.HttpContext.User.Identity?.IsAuthenticated == true || session.UserId != null ? "signed in" : "anonymous";

        // The error page keeps the query of the failed request, and must not fail too
        if (context.HttpContext.Request.Query.ContainsKey("fail") && context.ActionDescriptor.ViewEnginePath != "/Error")
        {
            throw new InvalidOperationException(FailureSecret);
        }
    }

    public void OnPageHandlerExecuted(PageHandlerExecutedContext context)
    {
    }
}

/// <summary>Stands for the branches of phase 5.</summary>
public class EveryDoctorHasABranch : IPublishedBranchCheck
{
    public Task<bool> HasPublishedBranchAsync(int doctorId) => Task.FromResult(true);
}

/// <summary>Accepts every token unless a test says otherwise. Null stands for a server with no provider.</summary>
public class SwitchableCaptchaVerifier : ICaptchaVerifier
{
    private readonly MissingCaptchaVerifier _real = new();

    public Func<string, bool> Accepts { get; set; } = _ => true;

    public Task<bool> VerifyAsync(string token)
    {
        var accepts = Accepts;
        return accepts == null ? _real.VerifyAsync(token) : Task.FromResult(accepts(token));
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

    /// <summary>What stands in for the Angular client's index page.</summary>
    public const string PortalPage = "<!DOCTYPE html><title>portal client</title>";

    public const int PublicPageLimit = 500;

    public const int PageReportLimit = 20;
    public const int PatientAccountLimit = 200;

    private readonly string _webRoot = Path.Combine(Path.GetTempPath(), "NabdaTests_" + Guid.NewGuid().ToString("N"));

    private readonly SqlTestDatabase _database = new();
    private readonly string _files = Path.Combine(Path.GetTempPath(), "NabdaTests_" + Guid.NewGuid().ToString("N"));
    private IHost _host;

    public HttpClient Client { get; private set; }

    public IServiceProvider Services => _host.Services;

    public TestServer Server => _host.GetTestServer();

    public string ConnectionString => _database.ConnectionString;

    public SwitchableCaptchaVerifier Captcha { get; } = new();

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
            ["App__ServerRootAddress"] = ApiTestBase.SiteAddress + "/",
            ["App__ClientRootAddress"] = ApiTestBase.PortalOrigin + "/",
            ["App__CorsOrigins"] = ApiTestBase.PortalOrigin,
            ["App__PortalOrigins"] = ApiTestBase.PortalOrigin,
            ["App__PatientOrigins"] = ApiTestBase.PatientOrigin,
            // Short, so that the failed logins do not make the tests slow
            ["App__LoginFailureDelayMilliseconds"] = ApiTestBase.FailureDelayMilliseconds.ToString(),
            // Out of the way: the limits have their own tests in Nabda.Web.Host.Tests
            ["RateLimiting__Global__PermitLimit"] = "100000",
            ["RateLimiting__TokenAuth__PermitLimit"] = "100000",
            ["RateLimiting__Refresh__PermitLimit"] = "100000",
            ["RateLimiting__Pages__PermitLimit"] = PublicPageLimit.ToString(),
            ["FileStorage__RootPath"] = _files,
            ["RateLimiting__PageReports__PermitLimit"] = PageReportLimit.ToString(),
            ["RateLimiting__PasswordReset__PermitLimit"] = "100000",
            ["RateLimiting__PatientAccounts__PermitLimit"] = PatientAccountLimit.ToString(),
            ["RateLimiting__DoctorRegistration__PermitLimit"] = "100000",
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
        CreateWebRoot();

        _host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .UseEnvironment(Environments.Production)
                .UseContentRoot(Path.Combine(SolutionDirectory(), "src", "Nabda.Web.Host"))
                .UseWebRoot(_webRoot)
                .UseStartup<Startup>()
                .ConfigureTestServices(services =>
                {
                    services.AddSingleton<IPasswordHasher<User>>(new ConflictingPasswordHasher(_database.ConnectionString));
                    services.Configure<MvcOptions>(options => options.Filters.Add(new PublicPageProbe()));
                }))
            .UseCastleWindsor(IocManager.Instance.IocContainer)
            .StartAsync();

        // Accounts made by the login tests have no doctor profile: they get their user ID
        IocManager.Instance.IocContainer.Register(
            Component.For<IDoctorIdLookup>().ImplementedBy<UserIdAsDoctorId>().LifestyleTransient().IsDefault());

        IocManager.Instance.IocContainer.Register(
            Component.For<ICaptchaVerifier>().Instance(Captcha).IsDefault(),
            // Branches come in phase 5
            Component.For<IPublishedBranchCheck>().ImplementedBy<EveryDoctorHasABranch>().IsDefault());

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
                     AppSettingNames.OtpPerNetworkPerHour,
                     AppSettingNames.OtpPlatformPerHour, AppSettingNames.OtpPlatformPerDay
                 })
        {
            await settings.ChangeSettingForApplicationAsync(name, "100000");
        }

        await unitOfWork.CompleteAsync();
    }

    public async Task DisposeAsync()
    {
        if (_host != null)
        {
            // Stops the background workers, or one of them could take the connection that drops the database
            await _host.StopAsync();
            _host.Dispose();
        }

        await _database.DropAsync();

        if (Directory.Exists(_files))
        {
            Directory.Delete(_files, true);
        }

        if (Directory.Exists(_webRoot))
        {
            Directory.Delete(_webRoot, true);
        }
    }

    /// <summary>The public site's files, and an index page where a deployment puts the Angular client's.</summary>
    private void CreateWebRoot()
    {
        var source = Path.Combine(SolutionDirectory(), "src", "Nabda.Web.Host", "wwwroot");

        foreach (var file in Directory.GetFiles(Path.Combine(source, "public"), "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(_webRoot, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(file, target);
        }

        File.WriteAllText(Path.Combine(_webRoot, "index.html"), PortalPage);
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
