using Abp.AutoMapper;
using Abp.Modules;
using Abp.Reflection.Extensions;
using Nabda.Authorization;

namespace Nabda;

[DependsOn(
    typeof(NabdaCoreModule),
    typeof(AbpAutoMapperModule))]
public class NabdaApplicationModule : AbpModule
{
    public override void PreInitialize()
    {
        Configuration.Authorization.Providers.Add<NabdaAuthorizationProvider>();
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
