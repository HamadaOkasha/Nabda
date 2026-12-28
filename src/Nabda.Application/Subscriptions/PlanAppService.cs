using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Editions;
using Nabda.Features;
using Nabda.Subscriptions.Dto;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

/// <summary>A plan is never deleted, because clinics and payments refer to it: take it off sale instead.</summary>
[AbpAuthorize(PermissionNames.Platform_Plans, PermissionNames.Platform_Payments_Confirm)]
public class PlanAppService : NabdaAppServiceBase, IPlanAppService
{
    private readonly IRepository<SubscriptionPlan> _plans;
    private readonly EditionManager _editionManager;

    public PlanAppService(IRepository<SubscriptionPlan> plans, EditionManager editionManager)
    {
        _plans = plans;
        _editionManager = editionManager;
    }

    // Also for who records a payment and chooses a plan
    public async Task<ListResultDto<PlanDto>> GetAllAsync()
    {
        var plans = await _plans.GetAll().OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToListAsync();
        var result = new List<PlanDto>();
        foreach (var plan in plans)
        {
            result.Add(await ToDtoAsync(plan));
        }

        return new ListResultDto<PlanDto>(result);
    }

    [AbpAuthorize(PermissionNames.Platform_Plans)]
    public async Task<PlanDto> CreateAsync(SavePlanInput input)
    {
        return await SaveAsync(new SubscriptionPlan(), input);
    }

    /// <summary>A new price counts from the next payment, a new limit at once.</summary>
    [AbpAuthorize(PermissionNames.Platform_Plans)]
    public async Task<PlanDto> UpdateAsync(SavePlanInput input)
    {
        return await SaveAsync(await _plans.GetAsync(input.Id), input);
    }

    private async Task<PlanDto> SaveAsync(SubscriptionPlan plan, SavePlanInput input)
    {
        if (decimal.Round(input.MonthlyPrice, 2) != input.MonthlyPrice)
        {
            throw new UserFriendlyException(L("ValidationMoney"));
        }

        var nameEn = input.NameEn.Trim();
        var nameAr = input.NameAr.Trim();
        if (await _plans.GetAll().AnyAsync(p => p.Id != plan.Id && (p.Name == nameEn || p.NameAr == nameAr)))
        {
            throw new UserFriendlyException(L("PlanNameTaken"));
        }

        plan.Name = plan.DisplayName = nameEn;
        plan.NameAr = nameAr;
        plan.MonthlyPrice = input.MonthlyPrice;
        plan.IsActive = input.IsActive;
        plan.SortOrder = input.SortOrder;
        await _plans.InsertOrUpdateAndGetIdAsync(plan);
        await _editionManager.SetFeatureValueAsync(
            plan.Id, NabdaFeatures.MaxBranches, input.MaxBranches.ToString(CultureInfo.InvariantCulture));
        await _editionManager.SetFeatureValueAsync(
            plan.Id, NabdaFeatures.MaxReceptionists, input.MaxReceptionists.Value.ToString(CultureInfo.InvariantCulture));
        await _editionManager.SetFeatureValueAsync(
            plan.Id, NabdaFeatures.MaxMonthlyMessages, input.MaxMonthlyMessages.ToString(CultureInfo.InvariantCulture));
        await CurrentUnitOfWork.SaveChangesAsync();

        // The cache has the old limits until this transaction ends
        return ToDto(plan, input.MaxBranches, input.MaxReceptionists.Value, input.MaxMonthlyMessages);
    }

    private async Task<PlanDto> ToDtoAsync(SubscriptionPlan plan)
    {
        return ToDto(
            plan,
            await GetLimitAsync(plan, NabdaFeatures.MaxBranches, NabdaFeatureProvider.DefaultMaxBranches),
            await GetLimitAsync(plan, NabdaFeatures.MaxReceptionists, NabdaFeatureProvider.DefaultMaxReceptionists),
            await GetLimitAsync(plan, NabdaFeatures.MaxMonthlyMessages, NabdaFeatureProvider.DefaultMaxMonthlyMessages));
    }

    private static PlanDto ToDto(
        SubscriptionPlan plan, int maxBranches, int maxReceptionists, int maxMonthlyMessages)
    {
        return new PlanDto
        {
            Id = plan.Id,
            NameAr = plan.NameAr,
            NameEn = plan.Name,
            MonthlyPrice = plan.MonthlyPrice,
            MaxBranches = maxBranches,
            MaxReceptionists = maxReceptionists,
            MaxMonthlyMessages = maxMonthlyMessages,
            IsActive = plan.IsActive,
            SortOrder = plan.SortOrder
        };
    }

    private async Task<int> GetLimitAsync(SubscriptionPlan plan, string feature, int defaultValue)
    {
        var value = await _editionManager.GetFeatureValueOrNullAsync(plan.Id, feature);

        return value == null ? defaultValue : int.Parse(value);
    }
}
