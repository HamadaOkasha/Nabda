using Abp.Application.Services.Dto;
using System.ComponentModel.DataAnnotations;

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

    /// <summary>On sale. Clinics that have the plan keep it either way.</summary>
    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }
}

public class PlanDto : SavePlanInput
{
}
