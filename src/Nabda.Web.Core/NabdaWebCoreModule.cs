using Abp.AspNetCore;
using Abp.AspNetCore.Configuration;
using Abp.AspNetCore.SignalR;
using Abp.Auditing;
using Abp.Configuration.Startup;
using Abp.Dependency;
using Abp.Modules;
using Abp.Reflection.Extensions;
using Abp.Runtime.Security;
using Abp.Zero.Configuration;
using Castle.MicroKernel.Registration;
using Nabda.Auditing;
using Nabda.Authentication;
using Nabda.Captcha;
using Nabda.Authentication.JwtBearer;
using Nabda.Configuration;
using Nabda.EntityFrameworkCore;
using Nabda.Files;
using Nabda.Notifications;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using System;
using System.IO;
using System.Text;

namespace Nabda
{
    [DependsOn(
         typeof(NabdaApplicationModule),
         typeof(NabdaEntityFrameworkModule),
         typeof(AbpAspNetCoreModule)
        , typeof(AbpAspNetCoreSignalRModule)
     )]
    public class NabdaWebCoreModule : AbpModule
    {
        private readonly IWebHostEnvironment _env;
        private readonly IConfigurationRoot _appConfiguration;

        public NabdaWebCoreModule(IWebHostEnvironment env)
        {
            _env = env;
            _appConfiguration = env.GetAppConfiguration();
        }

        public override void PreInitialize()
        {
            Configuration.DefaultNameOrConnectionString = _appConfiguration.GetRequired(NabdaConsts.ConnectionStringKey);

            var passPhrase = _appConfiguration.GetRequired(NabdaConsts.EncryptionPassPhraseKey, NabdaConsts.MinSecretLength);
            Configuration.Settings.SettingEncryptionConfiguration.DefaultPassPhrase = passPhrase;
            SimpleStringCipher.DefaultPassPhrase = passPhrase;

            // Read by seeding, only when an admin user has to be created
            Configuration.Set(NabdaConsts.InitialAdminPasswordKey, _appConfiguration[NabdaConsts.InitialAdminPasswordKey]);
            Configuration.Set(NabdaConsts.InitialAdminUserNameKey, _appConfiguration[NabdaConsts.InitialAdminUserNameKey]);

            // The client IP in audit logs and login attempts must not come from request headers
            Configuration.ReplaceService<IClientInfoProvider, ConnectionClientInfoProvider>(DependencyLifeStyle.Transient);

            // Outside Development the default stays, which refuses, until a provider is added
            if (_env.IsDevelopment())
            {
                Configuration.ReplaceService<ICaptchaVerifier, DevelopmentCaptchaVerifier>(DependencyLifeStyle.Transient);
            }

            // A request must not choose its tenant by header, cookie or domain: only the login token does.
            Configuration.MultiTenancy.Resolvers.Clear();

            // Use database for language management
            Configuration.Modules.Zero().LanguageManagement.EnableDbLocalization();

            Configuration.Modules.AbpAspNetCore()
                 .CreateControllersForAppServices(
                     typeof(NabdaApplicationModule).GetAssembly()
                 );

            ConfigureTokenAuth();
            ConfigureFileStorage();

            IocManager.IocContainer.Register(
                Component.For<LoginOptions>().Instance(LoginOptions.Create(_appConfiguration, _env.IsDevelopment())));
            IocManager.IocContainer.Register(Component.For<NotificationSettings>()
                .Instance(NotificationSettings.Read(_appConfiguration, _env.IsDevelopment())));
        }

        private void ConfigureFileStorage()
        {
            var options = FileStorageOptions.Create(
                _appConfiguration[FileStorageOptions.RootPathKey],
                _env.IsDevelopment(),
                _env.ContentRootPath,
                _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"));

            IocManager.IocContainer.Register(Component.For<FileStorageOptions>().Instance(options));
        }

        private void ConfigureTokenAuth()
        {
            IocManager.Register<TokenAuthConfiguration>();
            var tokenAuthConfig = IocManager.Resolve<TokenAuthConfiguration>();

            tokenAuthConfig.SecurityKey = new SymmetricSecurityKey(Encoding.ASCII.GetBytes(_appConfiguration.GetRequired(NabdaConsts.JwtSecurityKeyKey, NabdaConsts.MinSecretLength)));
            tokenAuthConfig.Issuer = _appConfiguration["Authentication:JwtBearer:Issuer"];
            tokenAuthConfig.Audience = _appConfiguration["Authentication:JwtBearer:Audience"];
            tokenAuthConfig.SigningCredentials = new SigningCredentials(tokenAuthConfig.SecurityKey, SecurityAlgorithms.HmacSha256);
            tokenAuthConfig.Expiration = TimeSpan.FromDays(1);
        }

        public override void Initialize()
        {
            IocManager.RegisterAssemblyByConvention(typeof(NabdaWebCoreModule).GetAssembly());

            // Here rather than in PostInitialize, so that a wrong setting stops startup before the database is used
            using (var senders = IocManager.ResolveAsDisposable<NotificationSenderSelector>())
            {
                senders.Object.EnsureConfigured();
            }
        }

        public override void PostInitialize()
        {
            IocManager.Resolve<ApplicationPartManager>()
                .AddApplicationPartsIfNotAddedBefore(typeof(NabdaWebCoreModule).Assembly);
        }
    }
}
