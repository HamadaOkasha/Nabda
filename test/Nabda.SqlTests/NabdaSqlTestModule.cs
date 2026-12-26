using Abp.Auditing;
using Abp.Configuration.Startup;
using Abp.Dependency;
using Abp.Modules;
using Abp.Net.Mail;
using Abp.Zero.Configuration;
using Castle.Core.Logging;
using Castle.MicroKernel.Registration;
using Castle.Windsor.MsDependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Nabda.EntityFrameworkCore;
using Nabda.Identity;
using Nabda.Notifications;
using Nabda.Otp;
using Nabda.Outbox;
using System.Transactions;

namespace Nabda.SqlTests;

[DependsOn(
    typeof(NabdaApplicationModule),
    typeof(NabdaEntityFrameworkModule)
    )]
public class NabdaSqlTestModule : AbpModule
{
    public NabdaSqlTestModule(NabdaEntityFrameworkModule entityFrameworkModule)
    {
        entityFrameworkModule.SkipDbSeed = true;
    }

    public override void PreInitialize()
    {
        Configuration.DefaultNameOrConnectionString = IocManager.Resolve<SqlTestDatabase>().ConnectionString;
        Configuration.UnitOfWork.IsolationLevel = IsolationLevel.ReadCommitted;

        Configuration.BackgroundJobs.IsJobExecutionEnabled = false;

        // Use database for language management
        Configuration.Modules.Zero().LanguageManagement.EnableDbLocalization();

        Configuration.ReplaceService<IEmailSender, NullEmailSender>(DependencyLifeStyle.Transient);
        Configuration.ReplaceService<IOutboxAlert, RecordingOutboxAlert>(DependencyLifeStyle.Singleton);
        Configuration.ReplaceService<IOtpAlert, RecordingOtpAlert>(DependencyLifeStyle.Singleton);
        Configuration.ReplaceService<IClientInfoProvider, TestClientInfoProvider>(DependencyLifeStyle.Singleton);

        IocManager.IocContainer.Register(
            Component.For<ILogger>().Instance(new RecordingLogger()),
            Component.For<NotificationSettings>().Instance(new NotificationSettings
            {
                IsDevelopment = true,
                SmsProvider = "Scripted"
            }));
    }

    public override void Initialize()
    {
        // The outbox handler and its script
        IocManager.RegisterAssemblyByConvention(typeof(NabdaSqlTestModule).Assembly);

        var services = new ServiceCollection();
        IdentityRegistrar.Register(services);
        WindsorRegistrationHelper.CreateServiceProvider(IocManager.IocContainer, services);
    }
}
