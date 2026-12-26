using System.Threading.Tasks;

namespace Nabda.Specialties;

/// <summary>
/// Implement this for every table that refers to a specialty. A specialty in use cannot be deleted.
/// <see cref="UsageRegistrar"/> registers the implementations.
/// </summary>
public interface ISpecialtyUsage
{
    Task<bool> IsInUseAsync(int specialtyId);
}
