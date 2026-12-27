using Abp;
using Abp.AspNetCore;
using Abp.AspNetCore.Dependency;
using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Modules;
using Abp.Runtime.Security;
using Castle.MicroKernel.Registration;
using Castle.Windsor.MsDependencyInjection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Nabda.Authorization.Users;
using Nabda.EntityFrameworkCore;
using Nabda.Files;
using Nabda.Identity;
using Nabda.Web.Host.Startup;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Tests;

[DependsOn(typeof(NabdaWebCoreModule))]
public class FilesTestModule : AbpModule
{
    public FilesTestModule(NabdaEntityFrameworkModule entityFrameworkModule)
    {
        entityFrameworkModule.SkipDbContextRegistration = true;
        entityFrameworkModule.SkipDbSeed = true;
    }

    public override void PreInitialize()
    {
        Configuration.UnitOfWork.IsTransactional = false;
        Configuration.BackgroundJobs.IsJobExecutionEnabled = false;
        // Each host of these tests has its own events: the shared bus would call the handlers of disposed hosts
        Configuration.EventBus.UseDefaultEventBus = false;
    }
}

/// <summary>
/// The real Web.Core module, authentication and page fallback, over an in-memory database.
/// </summary>
public sealed class FilesTestHost : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "nabda-host-" + Guid.NewGuid().ToString("N"));
    private readonly string _jwtKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly IocManager _iocManager = new IocManager();
    private IHost _host;
    private string _environment;

    public HttpClient Client { get; private set; }

    public string StorageRoot => Path.Combine(_folder, "files");

    private string ContentRoot => Path.Combine(_folder, "app");

    /// <param name="storageRoot">Relative to the content root. Outside it by default.</param>
    public static async Task<FilesTestHost> StartAsync(string storageRoot = null, string environment = null)
    {
        var host = new FilesTestHost { _environment = environment ?? Environments.Production };
        try
        {
            await host.RunAsync(storageRoot);
        }
        catch
        {
            host.Dispose();
            throw;
        }

        return host;
    }

    private async Task RunAsync(string storageRoot)
    {
        Directory.CreateDirectory(Path.Combine(ContentRoot, "wwwroot"));
        File.WriteAllText(Path.Combine(ContentRoot, "wwwroot", "index.html"), "<html>client</html>");
        File.WriteAllText(Path.Combine(ContentRoot, "appsettings.json"), JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["ConnectionStrings:Default"] = "not used",
            ["Encryption:PassPhrase"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            ["Authentication:JwtBearer:IsEnabled"] = "true",
            ["Authentication:JwtBearer:SecurityKey"] = _jwtKey,
            ["Authentication:JwtBearer:Issuer"] = "Nabda",
            ["Authentication:JwtBearer:Audience"] = "Nabda",
            ["FileStorage:RootPath"] = storageRoot == null ? StorageRoot : Path.Combine(ContentRoot, storageRoot),
            ["Notifications:Sms:Provider"] = "Disabled",
            ["Notifications:Email:Provider"] = "Disabled",
            ["Notifications:WhatsApp:Provider"] = "Disabled"
        }));

        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(ContentRoot, "appsettings.json"))
            .Build();
        var database = new DbContextOptionsBuilder<NabdaDbContext>().UseInMemoryDatabase(_folder).Options;

        _host = new HostBuilder()
            .UseCastleWindsor(_iocManager.IocContainer)
            .ConfigureWebHost(web => web
                .UseTestServer()
                .UseContentRoot(ContentRoot)
                .UseWebRoot(Path.Combine(ContentRoot, "wwwroot"))
                .UseEnvironment(_environment)
                .ConfigureServices(services =>
                {
                    services.AddControllersWithViews();
                    IdentityRegistrar.Register(services);
                    AuthConfigurer.Configure(services, configuration);
                    services.AddSingleton(database);
                    services.AddAbpWithoutCreatingServiceProvider<FilesTestModule>(o => o.IocManager = _iocManager);
                })
                .Configure(app =>
                {
                    app.UseAbp(o => o.UseAbpRequestLocalization = false);
                    SpaFallbackConfigurer.Use(app);
                    app.UseStaticFiles();
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(endpoints => endpoints.MapControllers());
                }))
            .Build();

        await _host.StartAsync();
        Client = _host.GetTestClient();
    }

    public T Resolve<T>() => _iocManager.Resolve<T>();

    public void AllowAll(FileCategory category)
    {
        _iocManager.IocContainer.Register(Component.For<IFileAccessPolicy>().Instance(new AllowPolicy(category)));
    }

    public async Task<T> InUnitOfWorkAsync<T>(Func<IIocResolver, Task<T>> work)
    {
        using var unitOfWork = _iocManager.Resolve<IUnitOfWorkManager>().Begin();
        var result = await work(_iocManager);
        await unitOfWork.CompleteAsync();
        return result;
    }

    /// <summary>Signs in as a new account: a token is refused unless its account exists and is active.</summary>
    public async Task SignInAsync(long userId, int? tenantId = null)
    {
        await InUnitOfWorkAsync(async ioc =>
        {
            using (ioc.Resolve<IUnitOfWorkManager>().Current.SetTenantId(tenantId))
            {
                var user = new User
                {
                    Id = userId, TenantId = tenantId, UserName = "user", Name = "Test", Surname = "User",
                    EmailAddress = "user@example.test", Password = "not-used", IsActive = true
                };
                user.SetNormalizedNames();
                return await ioc.Resolve<IRepository<User, long>>().InsertAsync(user);
            }
        });
        SendToken(userId, tenantId);
    }

    public void SendToken(long userId, int? tenantId = null)
    {
        var claims = new List<Claim> { new Claim(ClaimTypes.NameIdentifier, userId.ToString()) };
        if (tenantId.HasValue)
        {
            claims.Add(new Claim(AbpClaimTypes.TenantId, tenantId.Value.ToString()));
        }

        var token = new JwtSecurityToken("Nabda", "Nabda", claims, expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.ASCII.GetBytes(_jwtKey)), SecurityAlgorithms.HmacSha256));

        Client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
    }

    public void Dispose()
    {
        _host?.Dispose();
        _iocManager.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private sealed class AllowPolicy : IFileAccessPolicy
    {
        public FileCategory Category { get; }

        public AllowPolicy(FileCategory category)
        {
            Category = category;
        }

        public Task<bool> CanReadAsync(StoredFile file, long userId, int? tenantId) => Task.FromResult(true);
    }
}
