using Abp.Configuration.Startup;
using Abp.Dependency;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore.Uow;
using Abp.MultiTenancy;
using Nabda.EntityFrameworkCore.Seed.Host;
using Nabda.EntityFrameworkCore.Seed.Tenants;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Transactions;

namespace Nabda.EntityFrameworkCore.Seed;

public static class SeedHelper
{
    public static void SeedHostDb(IIocResolver iocResolver)
    {
        string initialAdminPassword;
        string initialAdminUserName;
        using (var configuration = iocResolver.ResolveAsDisposable<IAbpStartupConfiguration>())
        {
            initialAdminPassword = configuration.Object.Get<string>(NabdaConsts.InitialAdminPasswordKey);
            initialAdminUserName = configuration.Object.Get<string>(NabdaConsts.InitialAdminUserNameKey);
        }

        WithDbContext<NabdaDbContext>(
            iocResolver, context => SeedHostDb(context, initialAdminPassword, initialAdminUserName));
    }

    public static void SeedHostDb(
        NabdaDbContext context, string initialAdminPassword, string initialAdminUserName = null)
    {
        context.SuppressAutoSetTenantId = true;

        // Host seed
        new InitialHostDbBuilder(context, initialAdminPassword, initialAdminUserName).Create();

        // Default tenant seed (in host database).
        new DefaultTenantBuilder(context).Create();
        foreach (var tenantId in context.Tenants.IgnoreQueryFilters().Select(t => t.Id).ToList())
        {
            new TenantRolesBuilder(context, tenantId).Create();
        }

        new TenantRoleAndUserBuilder(context, 1, initialAdminPassword).Create();
    }

    private static void WithDbContext<TDbContext>(IIocResolver iocResolver, Action<TDbContext> contextAction)
        where TDbContext : DbContext
    {
        using (var uowManager = iocResolver.ResolveAsDisposable<IUnitOfWorkManager>())
        {
            using (var uow = uowManager.Object.Begin(TransactionScopeOption.Suppress))
            {
                var context = uowManager.Object.Current.GetDbContext<TDbContext>(MultiTenancySides.Host);

                contextAction(context);

                uow.Complete();
            }
        }
    }
}
