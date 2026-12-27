using Abp.Events.Bus;
using Abp.Modules;
using Abp.Reflection.Extensions;
using Abp.Runtime.Security;
using Nabda.Configuration;
using Nabda.EntityFrameworkCore;
using Nabda.Migrator.DependencyInjection;
using Castle.MicroKernel.Registration;
using Microsoft.Extensions.Configuration;
using System;

namespace Nabda.Migrator;

[DependsOn(typeof(NabdaEntityFrameworkModule))]
public class NabdaMigratorModule : AbpModule
{
    private readonly IConfigurationRoot _appConfiguration;

    public NabdaMigratorModule(NabdaEntityFrameworkModule abpProjectNameEntityFrameworkModule)
    {
        abpProjectNameEntityFrameworkModule.SkipDbSeed = true;

        var environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production";

        _appConfiguration = AppConfigurations.Get(
            typeof(NabdaMigratorModule).GetAssembly().GetDirectoryPathOrNull(),
            environmentName,
            addUserSecrets: environmentName == "Development"
        );
    }

    public override void PreInitialize()
    {
        Configuration.DefaultNameOrConnectionString = _appConfiguration.GetRequired(NabdaConsts.ConnectionStringKey);

        var passPhrase = _appConfiguration.GetRequired(NabdaConsts.EncryptionPassPhraseKey, NabdaConsts.MinSecretLength);
        Configuration.Settings.SettingEncryptionConfiguration.DefaultPassPhrase = passPhrase;
        SimpleStringCipher.DefaultPassPhrase = passPhrase;

        Configuration.Set(NabdaConsts.InitialAdminPasswordKey, _appConfiguration[NabdaConsts.InitialAdminPasswordKey]);
        Configuration.Set(NabdaConsts.InitialAdminUserNameKey, _appConfiguration[NabdaConsts.InitialAdminUserNameKey]);

        Configuration.BackgroundJobs.IsJobExecutionEnabled = false;
        Configuration.ReplaceService(
            typeof(IEventBus),
            () => IocManager.IocContainer.Register(
                Component.For<IEventBus>().Instance(NullEventBus.Instance)
            )
        );
    }

    public override void Initialize()
    {
        IocManager.RegisterAssemblyByConvention(typeof(NabdaMigratorModule).GetAssembly());
        ServiceCollectionRegistrar.Register(IocManager);
    }
}
