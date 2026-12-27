using System.Threading.Tasks;

namespace Nabda.Branches;

public interface IBranchLimit
{
    /// <summary>How many branches may be active at once.</summary>
    /// <param name="tenantId">The clinic, or null for a doctor who has not paid yet.</param>
    Task<int> GetMaxActiveAsync(int? tenantId);
}
