using System.Threading.Tasks;

namespace Nabda.Geography;

/// <summary>
/// Implement this for every table that refers to a geographic unit. A unit in use cannot be deleted.
/// <see cref="UsageRegistrar"/> registers the implementations.
/// </summary>
public interface IGeoUnitUsage
{
    Task<bool> IsInUseAsync(int geoUnitId);
}
