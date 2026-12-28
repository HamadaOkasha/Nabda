using Abp.Configuration;
using Abp.Modules;
using Abp.Reflection.Extensions;
using Abp.Timing;
using Abp.Zero;
using Abp.Zero.Configuration;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Configuration;
using Nabda.Data;
using Nabda.Features;
using Nabda.Localization;
using Nabda.MultiTenancy;
using Nabda.Timing;

namespace Nabda;

[DependsOn(typeof(AbpZeroCoreModule))]
public class NabdaCoreModule : AbpModule
{
    public override void PreInitialize()
    {
        Clock.Provider = ClockProviders.Utc; // Timestamps are stored, compared and returned in UTC

        IocManager.AddConventionalRegistrar(new UsageRegistrar());

        // A host without current time zone data for Egypt must not start.
        _ = EgyptTime.Zone;

        Configuration.Auditing.IsEnabledForAnonymousUsers = true;

        // Declare entity types
        Configuration.Modules.Zero().EntityTypes.Tenant = typeof(Tenant);
        Configuration.Modules.Zero().EntityTypes.Role = typeof(Role);
        Configuration.Modules.Zero().EntityTypes.User = typeof(User);

        NabdaLocalizationConfigurer.Configure(Configuration.Localization);

        // Enable this line to create a multi-tenant application.
        Configuration.MultiTenancy.IsEnabled = NabdaConsts.MultiTenancyEnabled;

        // Data isolation (docs/Database_Design.md, section 1)
        Configuration.UnitOfWork.RegisterFilter(NabdaDataFilters.OwnerDoctor, true);
        Configuration.UnitOfWork.RegisterFilter(NabdaDataFilters.ClinicData, true);
        Configuration.UnitOfWork.RegisterFilter(NabdaDataFilters.AssignOwnerToClinic, false);
        Configuration.UnitOfWork.IsolationLevel = System.Transactions.IsolationLevel.ReadCommitted; // ABP's default reads uncommitted data

        Configuration.Caching.Configure(
            UserManager.ActiveCacheName,
            cache => cache.DefaultAbsoluteExpireTimeFactory = _ => Clock.Now.AddMinutes(1));

        Configuration.Caching.Configure(
            UserManager.ActiveTenantCacheName,
            cache => cache.DefaultAbsoluteExpireTimeFactory = _ => Clock.Now.AddMinutes(1));

        // Configure roles
        AppRoleConfig.Configure(Configuration.Modules.Zero().RoleManagement);

        Configuration.Settings.Providers.Add<AppSettingProvider>();
        Configuration.Features.Providers.Add<NabdaFeatureProvider>();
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
