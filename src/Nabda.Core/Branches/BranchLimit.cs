using Abp.Application.Editions;
using Abp.Application.Features;
using Abp.Dependency;
using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Nabda.Features;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Branches;

/// <summary>The plan's limit. Before payment there is no plan yet, so it is that of the highest one.</summary>
public class BranchLimit : IBranchLimit, ITransientDependency
{
    private readonly IRepository<Edition> _editions;
    private readonly IRepository<EditionFeatureSetting, long> _editionFeatures;
    private readonly IFeatureChecker _featureChecker;

    public BranchLimit(
        IRepository<Edition> editions,
        IRepository<EditionFeatureSetting, long> editionFeatures,
        IFeatureChecker featureChecker)
    {
        _editions = editions;
        _editionFeatures = editionFeatures;
        _featureChecker = featureChecker;
    }

    public async Task<int> GetMaxActiveAsync(int? tenantId)
    {
        if (tenantId != null)
        {
            return int.Parse(await _featureChecker.GetValueAsync(tenantId.Value, NabdaFeatures.MaxBranches));
        }

        var editionIds = await _editions.GetAll().Select(e => e.Id).ToListAsync(); // Without the deleted plans
        var values = await _editionFeatures.GetAll()
            .Where(f => f.Name == NabdaFeatures.MaxBranches && editionIds.Contains(f.EditionId))
            .ToDictionaryAsync(f => f.EditionId, f => int.Parse(f.Value));

        // A plan that says nothing has the default
        return editionIds
            .Select(id => values.TryGetValue(id, out var value) ? value : NabdaFeatureProvider.DefaultMaxBranches)
            .DefaultIfEmpty(NabdaFeatureProvider.DefaultMaxBranches)
            .Max();
    }
}
