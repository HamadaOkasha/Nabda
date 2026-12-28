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

    /// <summary>Whether doctors can write medical records.</summary>
    public bool MedicalRecords { get; set; } = NabdaFeatureProvider.DefaultMedicalRecords;

    /// <summary>Whether they can add files to them.</summary>
    public bool MedicalAttachments { get; set; } = NabdaFeatureProvider.DefaultMedicalAttachments;

    /// <summary>New visits give a right to follow-ups, as the doctor sets for each service.</summary>
    public bool FollowUps { get; set; } = NabdaFeatureProvider.DefaultFollowUps;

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
            await limits.GetAsync(plan.Id, NabdaFeatures.MaxMonthlyMessages),
            await limits.IncludesAsync(plan.Id, NabdaFeatures.MedicalRecords),
            await limits.IncludesAsync(plan.Id, NabdaFeatures.MedicalAttachments),
            await limits.IncludesAsync(plan.Id, NabdaFeatures.FollowUps));
    }

    internal static PlanDto From(
        SubscriptionPlan plan,
        int maxBranches,
        int maxReceptionists,
        int maxMonthlyMessages,
        bool medicalRecords,
        bool medicalAttachments,
        bool followUps)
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
            MedicalRecords = medicalRecords,
            MedicalAttachments = medicalAttachments,
            FollowUps = followUps,
            IsActive = plan.IsActive,
            SortOrder = plan.SortOrder
        };
    }
}
