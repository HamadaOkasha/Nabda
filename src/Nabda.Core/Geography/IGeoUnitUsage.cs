using Abp.Dependency;
using System.Threading.Tasks;

namespace Nabda.Geography;

/// <summary>
/// Implement this for every table that refers to a geographic unit. A unit in use cannot be deleted.
/// Implementations are registered by convention.
/// </summary>
public interface IGeoUnitUsage : ITransientDependency
{
    Task<bool> IsInUseAsync(int geoUnitId);
}
