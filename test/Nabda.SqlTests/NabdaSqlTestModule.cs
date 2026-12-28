using System.Threading.Tasks;
using Nabda.Doctors;
﻿using Abp.Auditing;
using Abp.Configuration.Startup;
using Abp.Dependency;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore.Configuration;
using Abp.Modules;
using Abp.Net.Mail;
using Abp.Zero.Configuration;
using Castle.Core.Logging;
using Castle.MicroKernel.Registration;
using Castle.Windsor.MsDependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Bookings;
using Nabda.Data;
using Nabda.EntityFrameworkCore;
using Nabda.Files;
using Nabda.Identity;
using Nabda.Tests.Isolation;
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
        entityFrameworkModule.SkipDbContextRegistration = true; // Registered below, with the test-only entities
    }

    public override void PreInitialize()
    {
        Configuration.DefaultNameOrConnectionString = IocManager.Resolve<SqlTestDatabase>().ConnectionString;

        Configuration.Modules.AbpEfCore().UseAbpQueryCompiler = true; // As in NabdaEntityFrameworkModule
        Configuration.Modules.AbpEfCore().AddDbContext<NabdaDbContext>(options =>
        {
            if (options.ExistingConnection != null)
            {
                NabdaDbContextConfigurer.Configure(options.DbContextOptions, options.ExistingConnection);
            }
            else
            {
                NabdaDbContextConfigurer.Configure(options.DbContextOptions, options.ConnectionString);
            }

            options.DbContextOptions.ReplaceService<IModelCustomizer, SampleModelCustomizer>();
            options.DbContextOptions.AddInterceptors(TestDeadlocks.Instance);
        });

        Configuration.ReplaceService<IConnectionStringResolver, TestConnectionStringResolver>(DependencyLifeStyle.Transient);
        Configuration.BackgroundJobs.IsJobExecutionEnabled = false;

        // Use database for language management
        Configuration.Modules.Zero().LanguageManagement.EnableDbLocalization();

        Configuration.ReplaceService<IEmailSender, NullEmailSender>(DependencyLifeStyle.Transient);
        Configuration.ReplaceService<IOutboxAlert, RecordingOutboxAlert>(DependencyLifeStyle.Singleton);
        Configuration.ReplaceService<IOtpAlert, RecordingOtpAlert>(DependencyLifeStyle.Singleton);
        Configuration.ReplaceService<IClientInfoProvider, TestClientInfoProvider>(DependencyLifeStyle.Singleton);

        IocManager.IocContainer.Register(
            Component.For<ISubscriptionStatus, TestSubscriptions>().ImplementedBy<TestSubscriptions>().IsDefault(),
            Component.For<IPublishedBranchCheck, FakeBranches>().ImplementedBy<FakeBranches>().IsDefault(),
            Component.For<FileStorageOptions>().Instance(new FileStorageOptions(StoredFile_Tests.Root)),
            Component.For<Nabda.PublicPages.PublicSiteAddress>()
                .Instance(new Nabda.PublicPages.PublicSiteAddress("https://example.test", "https://portal.test")),
            Component.For<ICurrentDoctor>().ImplementedBy<TestCurrentDoctor>().IsDefault(),
            Component.For<ILogger>().Instance(new RecordingLogger()),
            Component.For<NotificationSettings>().Instance(new NotificationSettings
            {
                IsDevelopment = true,
                SmsProvider = "Scripted",
                // Tests of WhatsApp turn it on
                WhatsAppProvider = "Disabled"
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

/// <summary>Stands for the branches of phase 5: every doctor has a published one, unless a test says not.</summary>
/// <summary>Every clinic has paid, except those named here.</summary>
public class TestSubscriptions : ISubscriptionStatus
{
    public System.Collections.Concurrent.ConcurrentDictionary<int, bool> Ended { get; } = new();

    public Task<bool> AllowsBookingAsync(int tenantId) => Task.FromResult(!Ended.ContainsKey(tenantId));
}

public class FakeBranches : IPublishedBranchCheck
{
    public bool HasBranch { get; set; } = true;

    public Task<bool> HasPublishedBranchAsync(int doctorId) => Task.FromResult(HasBranch);
}
