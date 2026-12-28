using Abp.Dependency;
using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Medical;

/// <summary>Who wrote a medical record, or acted on an absence: users of the current clinic.</summary>
public class MedicalAuthors : ITransientDependency
{
    private readonly IRepository<User, long> _users;

    public MedicalAuthors(IRepository<User, long> users)
    {
        _users = users;
    }

    public async Task<IReadOnlyDictionary<long, string>> GetNamesAsync(IEnumerable<long?> ids)
    {
        var known = ids.Where(id => id != null).Select(id => id.Value).Distinct().ToList();

        return await _users.GetAll().Where(u => known.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name);
    }
}
