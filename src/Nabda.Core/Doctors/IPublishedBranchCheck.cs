using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>Publishing needs a branch that is published and active (D-03).</summary>
public interface IPublishedBranchCheck
{
    Task<bool> HasPublishedBranchAsync(int doctorId);
}
