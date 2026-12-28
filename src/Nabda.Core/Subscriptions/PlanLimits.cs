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
