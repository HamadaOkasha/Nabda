using Abp.Application.Features;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.MultiTenancy;
using Abp.Runtime.Session;
using Abp.Timing;
using Nabda.Authorization;
using Nabda.Branches;
using Nabda.Features;
using Nabda.Subscriptions.Dto;
using Nabda.Timing;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

[AbpAuthorize(PermissionNames.Clinic_Subscription)]
public class SubscriptionAppService : NabdaAppServiceBase, ISubscriptionAppService
{
    private readonly IRepository<Subscription> _subscriptions;
    private readonly IRepository<SubscriptionPlan> _plans;
    private readonly IBranchLimit _branchLimit;
    private readonly IFeatureChecker _featureChecker;

    public SubscriptionAppService(
        IRepository<Subscription> subscriptions,
        IRepository<SubscriptionPlan> plans,
        IBranchLimit branchLimit,
        IFeatureChecker featureChecker)
    {
        _subscriptions = subscriptions;
        _plans = plans;
        _branchLimit = branchLimit;
        _featureChecker = featureChecker;
    }

    public async Task<SubscriptionDto> GetAsync()
    {
        var tenantId = AbpSession.GetTenantId();
        var subscription = await _subscriptions.FirstOrDefaultAsync(s => s.TenantId == tenantId)
            ?? throw new EntityNotFoundException(typeof(Subscription), tenantId);
        var plan = await _plans.GetAsync(subscription.PlanId);

        return new SubscriptionDto
        {
            PlanNameAr = plan.NameAr,
            PlanNameEn = plan.Name,
            MonthlyPrice = plan.MonthlyPrice,
            Stage = ClinicActivationAppService.GetStage(subscription, EgyptTime.Today(Clock.Now)),
            PeriodEnd = subscription.PeriodEnd,
            MaxBranches = await _branchLimit.GetMaxActiveAsync(tenantId),
            MaxReceptionists = int.Parse(await _featureChecker.GetValueAsync(tenantId, NabdaFeatures.MaxReceptionists)),
            MaxMonthlyMessages = int.Parse(await _featureChecker.GetValueAsync(tenantId, NabdaFeatures.MaxMonthlyMessages))
        };
    }
}
