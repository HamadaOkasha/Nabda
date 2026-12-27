using Abp.Application.Editions;
using Nabda.Data;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Subscriptions;

/// <summary>
/// What doctors pay for each month. Its limits are ABP features (<see cref="Features.NabdaFeatures"/>), not columns.
/// <see cref="Edition.Name"/> is the English name.
/// </summary>
[PlatformData]
public class SubscriptionPlan : Edition
{
    public const int MaxPlanNameLength = MaxNameLength;
    public const decimal MaxPrice = 100_000;

    [Required]
    [StringLength(MaxPlanNameLength)]
    public string NameAr { get; set; }

    /// <summary>In Egyptian pounds.</summary>
    public decimal MonthlyPrice { get; set; }

    /// <summary>A plan that is not on sale stays with the clinics that have it.</summary>
    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }
}
