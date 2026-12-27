using Abp.Dependency;
using Nabda.Authorization.Users;
using System.Threading.Tasks;

namespace Nabda.Data;

/// <summary>There are no doctor profiles yet. The task that adds them (D-01) replaces this.</summary>
public class NullDoctorIdLookup : IDoctorIdLookup, ITransientDependency
{
    public Task<int?> FindAsync(User user) => Task.FromResult<int?>(null);
}
