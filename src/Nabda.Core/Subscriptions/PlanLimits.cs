using Abp.Dependency;
using Nabda.Editions;
using Nabda.Features;
using System;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

/// <summary>What a plan allows, by the names of <see cref="NabdaFeatures"/>.</summary>
public class PlanLimits : ITransientDependency
{
    private readonly EditionManager _editionManager;

    public PlanLimits(EditionManager editionManager)
    {
        _editionManager = editionManager;
    }

    /// <summary>Whether the plan includes something.</summary>
    public async Task<bool> IncludesAsync(int planId, string feature)
    {
        var value = await _editionManager.GetFeatureValueOrNullAsync(planId, feature);

        return value != null
            ? bool.Parse(value)
            : feature switch
            {
                NabdaFeatures.MedicalRecords => NabdaFeatureProvider.DefaultMedicalRecords,
                NabdaFeatures.MedicalAttachments => NabdaFeatureProvider.DefaultMedicalAttachments,
                NabdaFeatures.FollowUps => NabdaFeatureProvider.DefaultFollowUps,
                _ => throw new ArgumentOutOfRangeException(nameof(feature))
            };
    }

    public async Task<int> GetAsync(int planId, string feature)
    {
        var value = await _editionManager.GetFeatureValueOrNullAsync(planId, feature);

        return value != null
            ? int.Parse(value)
            : feature switch
            {
                NabdaFeatures.MaxBranches => NabdaFeatureProvider.DefaultMaxBranches,
                NabdaFeatures.MaxReceptionists => NabdaFeatureProvider.DefaultMaxReceptionists,
                NabdaFeatures.MaxMonthlyMessages => NabdaFeatureProvider.DefaultMaxMonthlyMessages,
                _ => throw new ArgumentOutOfRangeException(nameof(feature))
            };
    }
}
