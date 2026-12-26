using Abp.Dependency;
using System.Threading.Tasks;

namespace Nabda.Specialties;

/// <summary>
/// Implement this for every table that refers to a specialty. A specialty in use cannot be deleted.
/// Implementations are registered by convention.
/// </summary>
public interface ISpecialtyUsage : ITransientDependency
{
    Task<bool> IsInUseAsync(int specialtyId);
}
