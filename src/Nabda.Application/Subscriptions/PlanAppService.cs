using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Configuration;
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
    private readonly PlanLimits _limits;

    public PlanAppService(IRepository<SubscriptionPlan> plans, EditionManager editionManager, PlanLimits limits)
    {
        _plans = plans;
        _editionManager = editionManager;
        _limits = limits;
    }

    // Also for who records a payment and chooses a plan
    public async Task<ListResultDto<PlanDto>> GetAllAsync()
    {
        var plans = await _plans.GetAll().OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToListAsync();
        var result = new List<PlanDto>();
        foreach (var plan in plans)
        {
            result.Add(await PlanDto.FromAsync(plan, _limits));
        }

        return new ListResultDto<PlanDto>(result);
    }

    [AbpAuthorize(PermissionNames.Platform_Plans)]
    public async Task<PlanDto> CreateAsync(SavePlanInput input)
    {
        return await SaveAsync(new SubscriptionPlan(), input);
    }

    /// <summary>A new price counts from the next payment, a new limit at once. What a clinic has already written stays readable.</summary>
    [AbpAuthorize(PermissionNames.Platform_Plans)]
    public async Task<PlanDto> UpdateAsync(SavePlanInput input)
    {
        return await SaveAsync(await _plans.GetAsync(input.Id), input);
    }

    [AbpAuthorize(PermissionNames.Platform_Plans)]
    public async Task<PaymentInstructionsDto> GetPaymentInstructionsAsync()
    {
        return new PaymentInstructionsDto
        {
            TextAr = await SettingManager.GetSettingValueForApplicationAsync(AppSettingNames.PaymentInstructionsAr),
            TextEn = await SettingManager.GetSettingValueForApplicationAsync(AppSettingNames.PaymentInstructionsEn)
        };
    }

    [AbpAuthorize(PermissionNames.Platform_Plans)]
    public async Task UpdatePaymentInstructionsAsync(PaymentInstructionsDto input)
    {
        await SettingManager.ChangeSettingForApplicationAsync(
            AppSettingNames.PaymentInstructionsAr, input.TextAr.Trim());
        await SettingManager.ChangeSettingForApplicationAsync(
            AppSettingNames.PaymentInstructionsEn, input.TextEn.Trim());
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

        // Files belong to a record
        var medicalAttachments = input.MedicalRecords && input.MedicalAttachments;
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
        await _editionManager.SetFeatureValueAsync(
            plan.Id, NabdaFeatures.MedicalRecords, NabdaFeatureProvider.ToText(input.MedicalRecords));
        await _editionManager.SetFeatureValueAsync(
            plan.Id, NabdaFeatures.MedicalAttachments, NabdaFeatureProvider.ToText(medicalAttachments));
        await _editionManager.SetFeatureValueAsync(
            plan.Id, NabdaFeatures.FollowUps, NabdaFeatureProvider.ToText(input.FollowUps));
        await CurrentUnitOfWork.SaveChangesAsync();

        // The cache has the old limits until this transaction ends
        return PlanDto.From(
            plan, input.MaxBranches, input.MaxReceptionists.Value, input.MaxMonthlyMessages,
            input.MedicalRecords, medicalAttachments, input.FollowUps);
    }
}
