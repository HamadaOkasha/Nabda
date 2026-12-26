using Abp.Configuration;
using Abp.Localization;
using Abp.Modules;
using Abp.Reflection.Extensions;
using Abp.Timing;
using Abp.Zero;
using Abp.Zero.Configuration;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Configuration;
using Nabda.Localization;
using Nabda.MultiTenancy;
using Nabda.Outbox;
using Nabda.Timing;

namespace Nabda;

[DependsOn(typeof(AbpZeroCoreModule))]
public class NabdaCoreModule : AbpModule
{
    public override void PreInitialize()
    {
        // Must be added before any module registers its assembly
        IocManager.AddConventionalRegistrar(new OutboxHandlerRegistrar());

        Configuration.Auditing.IsEnabledForAnonymousUsers = true;

        // Declare entity types
        Configuration.Modules.Zero().EntityTypes.Tenant = typeof(Tenant);
        Configuration.Modules.Zero().EntityTypes.Role = typeof(Role);
        Configuration.Modules.Zero().EntityTypes.User = typeof(User);

        NabdaLocalizationConfigurer.Configure(Configuration.Localization);

        // Enable this line to create a multi-tenant application.
        Configuration.MultiTenancy.IsEnabled = NabdaConsts.MultiTenancyEnabled;

        // Configure roles
        AppRoleConfig.Configure(Configuration.Modules.Zero().RoleManagement);

        Configuration.Settings.Providers.Add<AppSettingProvider>();

        Configuration.Localization.Languages.Add(new LanguageInfo("fa", "فارسی", "famfamfam-flags ir"));
    }

    public override void Initialize()
    {
        IocManager.RegisterAssemblyByConvention(typeof(NabdaCoreModule).GetAssembly());
    }

    public override void PostInitialize()
    {
        IocManager.Resolve<ISettingDefinitionManager>()
            .GetSettingDefinition(AbpZeroSettingNames.UserManagement.PasswordComplexity.RequiredLength)
            .DefaultValue = NabdaConsts.MinPasswordLength.ToString();

        IocManager.Resolve<AppTimes>().StartupTime = Clock.Now;
    }
}
