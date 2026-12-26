using Abp.AutoMapper;
using Abp.Modules;
using Abp.Reflection.Extensions;
using Nabda.Authorization;
using Nabda.Geography;
using Nabda.Specialties;
using Abp.Timing;

namespace Nabda;

[DependsOn(
    typeof(NabdaCoreModule),
    typeof(AbpAutoMapperModule))]
public class NabdaApplicationModule : AbpModule
{
    public override void PreInitialize()
    {
        Configuration.Authorization.Providers.Add<NabdaAuthorizationProvider>();

        // Changes made by another process, such as the migrator, show after at most an hour.
        foreach (var cacheName in new[] { SpecialtyCacheInvalidator.CacheName, GeoUnitCacheInvalidator.CacheName })
        {
            Configuration.Caching.Configure(
                cacheName,
                cache => cache.DefaultAbsoluteExpireTimeFactory = _ => Clock.Now.AddHours(1));
        }
    }

    public override void Initialize()
    {
        var thisAssembly = typeof(NabdaApplicationModule).GetAssembly();

        IocManager.RegisterAssemblyByConvention(thisAssembly);

        Configuration.Modules.AbpAutoMapper().Configurators.Add(
            // Scan the assembly for classes which inherit from AutoMapper.Profile
            cfg => cfg.AddMaps(thisAssembly)
        );
    }
}
