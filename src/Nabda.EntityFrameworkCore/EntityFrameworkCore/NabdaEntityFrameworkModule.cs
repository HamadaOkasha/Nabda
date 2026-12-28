using Abp.Configuration.Startup;
using Abp.Dependency;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore.Configuration;
using Abp.Modules;
using Abp.Reflection.Extensions;
using Abp.Zero.EntityFrameworkCore;
using Nabda.EntityFrameworkCore.Seed;

namespace Nabda.EntityFrameworkCore;

[DependsOn(
    typeof(NabdaCoreModule),
    typeof(AbpZeroCoreEntityFrameworkCoreModule))]
public class NabdaEntityFrameworkModule : AbpModule
{
    /* Used it tests to skip dbcontext registration, in order to use in-memory database of EF Core */
    public bool SkipDbContextRegistration { get; set; }

    public bool SkipDbSeed { get; set; }

    public override void PreInitialize()
    {
        // All tenants share one database. This replaces ABP's resolver, which reads AbpTenants.ConnectionString.
        Configuration.ReplaceService<IConnectionStringResolver, DefaultConnectionStringResolver>(DependencyLifeStyle.Transient);

        if (!SkipDbContextRegistration)
        {
            // Without it no query can use an index on TenantId, and each one reads the rows of all clinics
            Configuration.Modules.AbpEfCore().UseAbpQueryCompiler = true;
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
            });
        }
    }

    public override void Initialize()
    {
        IocManager.RegisterAssemblyByConvention(typeof(NabdaEntityFrameworkModule).GetAssembly());
    }

    public override void PostInitialize()
    {
        if (!SkipDbSeed)
        {
            SeedHelper.SeedHostDb(IocManager);
        }
    }
}
