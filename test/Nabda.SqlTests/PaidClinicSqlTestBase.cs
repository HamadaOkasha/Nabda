using Abp.Configuration;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Localization;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Editions;
using Nabda.Features;
using Nabda.Geography;
using Nabda.MultiTenancy;
using Nabda.Subscriptions;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>Doctors who pay for a plan, and the clinics they get.</summary>
public abstract class PaidClinicSqlTestBase : DoctorSqlTestBase
{
    protected const decimal Price = 299.50m;

    protected PaidClinicSqlTestBase(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    protected ClinicActivationManager Activation => Resolve<ClinicActivationManager>();

    protected static PaymentDetails Cash() => new(1, PlatformPaymentMethod.Cash, null, Price, Today, null);

    protected async Task ActivateAsync(long userId, int planId, PaymentDetails payment = null)
    {
        var application = await ApplicationAsync(userId);
        await AsReviewerAsync(() => Activation.ActivateAsync(
            application.Id, application.RowVersion, planId, payment ?? Cash()));
    }

    protected async Task ApproveAsync(long userId)
    {
        var application = await ApplicationAsync(userId);
        await AsReviewerAsync(() => Activation.ApproveAsync(application.Id, application.RowVersion, null));
    }

    protected Task RenewAsync(Subscription seen)
    {
        return AsReviewerAsync(() => Activation.RenewAsync(seen.Id, seen.RowVersion, null, Cash()));
    }

    protected Task<int> PlanAsync(int maxBranches = 5, bool isActive = true, decimal price = Price, int maxReceptionists = 5)
    {
        var name = Guid.NewGuid().ToString("N");

        return InUnitOfWorkAsync(async () =>
        {
            var id = await Resolve<IRepository<SubscriptionPlan>>().InsertAndGetIdAsync(new SubscriptionPlan
            {
                Name = name, DisplayName = name, NameAr = name, MonthlyPrice = price, IsActive = isActive
            });
            await Resolve<EditionManager>().SetFeatureValueAsync(id, NabdaFeatures.MaxBranches, maxBranches.ToString());
            await Resolve<EditionManager>().SetFeatureValueAsync(
                id, NabdaFeatures.MaxReceptionists, maxReceptionists.ToString());
            return id;
        });
    }

    protected async Task<List<int>> AddBranchesAsync(long userId, params bool[] published)
    {
        var doctorId = (await DoctorAsync(userId)).Id;
        TestCurrentDoctor.Id.Value = doctorId;
        var name = Guid.NewGuid().ToString("N");
        var geoUnitId = await InUnitOfWorkAsync(() => Resolve<IRepository<GeoUnit>>().InsertAndGetIdAsync(
            new GeoUnit { Level = GeoLevel.Markaz, NameAr = name, NameEn = name, NormalizedName = name }));
        var result = new List<int>();
        foreach (var isPublished in published)
        {
            result.Add(await InUnitOfWorkAsync(() => Resolve<IRepository<Branch>>().InsertAndGetIdAsync(new Branch
            {
                OwnerDoctorId = doctorId, Name = "b", Address = "a", GeoUnitId = geoUnitId, IsPublished = isPublished
            })));
        }

        return result;
    }

    protected async Task DeleteBranchAsync(long userId, int branchId)
    {
        TestCurrentDoctor.Id.Value = (await DoctorAsync(userId)).Id;
        await InUnitOfWorkAsync(() => Resolve<IRepository<Branch>>().DeleteAsync(branchId));
    }

    protected Task InClinicAsync(int tenantId, Func<Task> work)
    {
        return InUnitOfWorkAsync(async () =>
        {
            using (Resolve<IUnitOfWorkManager>().Current.SetTenantId(tenantId))
            {
                await work();
            }
        });
    }

    protected Task<User> UserAsync(long userId)
    {
        return InUnitOfWorkAsync(async () =>
            await (await ContextAsync()).Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == userId));
    }

    protected Task<bool> AllowsBookingAsync(int tenantId)
    {
        return InUnitOfWorkAsync(() => Resolve<SubscriptionStatus>().AllowsBookingAsync(tenantId));
    }

    protected Task<Subscription> SubscriptionAsync(int tenantId)
    {
        return InUnitOfWorkAsync(async () =>
            await (await ContextAsync()).Subscriptions.AsNoTracking().SingleAsync(s => s.TenantId == tenantId));
    }

    /// <summary>The next period starts the day after, so the day of the month moves with the end.</summary>
    protected Task SetPeriodEndAsync(int subscriptionId, DateOnly date)
    {
        return InUnitOfWorkAsync(async () =>
        {
            var subscription = await Resolve<IRepository<Subscription>>().GetAsync(subscriptionId);
            subscription.PeriodEnd = date;
            subscription.AnchorDay = date.AddDays(1).Day;
        });
    }

    protected async Task<List<(DateOnly, DateOnly)>> PeriodsAsync(int subscriptionId)
    {
        var periods = await InUnitOfWorkAsync(async () => await (await ContextAsync()).SubscriptionPeriods.AsNoTracking()
            .Where(p => p.SubscriptionId == subscriptionId).OrderBy(p => p.Id).ToListAsync());

        return periods.ConvertAll(p => (p.StartDate, p.EndDate));
    }
}
