using Abp.Application.Services.Dto;
using Nabda.Features;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;

namespace Nabda.Subscriptions.Dto;

public class SavePlanInput : EntityDto
{
    [Required]
    [StringLength(SubscriptionPlan.MaxPlanNameLength)]
    public string NameAr { get; set; }

    [Required]
    [StringLength(SubscriptionPlan.MaxPlanNameLength)]
    public string NameEn { get; set; }

    [Range(0, (double)SubscriptionPlan.MaxPrice)]
    public decimal MonthlyPrice { get; set; }

    [Range(1, 20)]
    public int MaxBranches { get; set; }

    /// <summary>Zero is a choice, so leaving it out is refused.</summary>
    [Required]
    [Range(0, 50)]
    public int? MaxReceptionists { get; set; }

    /// <summary>After them, only the reminders of the clinic stop until the next month.</summary>
    [Range(0, 100000)]
    public int MaxMonthlyMessages { get; set; } = NabdaFeatureProvider.DefaultMaxMonthlyMessages;

    /// <summary>On sale. Clinics that have the plan keep it either way.</summary>
    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }
}

public class PlanDto : SavePlanInput
{
    internal static async Task<PlanDto> FromAsync(SubscriptionPlan plan, PlanLimits limits)
    {
        return From(
            plan,
            await limits.GetAsync(plan.Id, NabdaFeatures.MaxBranches),
            await limits.GetAsync(plan.Id, NabdaFeatures.MaxReceptionists),
            await limits.GetAsync(plan.Id, NabdaFeatures.MaxMonthlyMessages));
    }

    internal static PlanDto From(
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
}
