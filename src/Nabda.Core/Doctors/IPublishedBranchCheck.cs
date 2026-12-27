using Abp.Dependency;
using Castle.Core.Logging;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>
/// PHASE 5: publishing needs a branch that is published and active (D-03). Branches are not in this code yet, so
/// <see cref="NoPublishedBranchCheck"/> stands in. When they arrive, BranchManager implements this interface and
/// the stand-in is deleted; a test fails until it is.
/// </summary>
/// <remarks>The caller may run outside the doctor's tenant: find the branches by the doctor's ID alone.</remarks>
public interface IPublishedBranchCheck
{
    Task<bool> HasPublishedBranchAsync(int doctorId);
}

/// <summary>PHASE 5: delete. Until then no doctor has a branch, so nothing can be sent for publishing.</summary>
public class NoPublishedBranchCheck : IPublishedBranchCheck, ITransientDependency
{
    public ILogger Logger { get; set; } = NullLogger.Instance;

    public Task<bool> HasPublishedBranchAsync(int doctorId)
    {
        Logger.Warn("Branches are not available yet, so publishing asks for one that cannot exist.");
        return Task.FromResult(false);
    }
}
