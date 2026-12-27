using Abp.Dependency;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>There are no appointments yet. The booking replaces this class with its own.</summary>
public class NoAffectedAppointments : IAffectedAppointments, ITransientDependency
{
    public Task<IReadOnlyList<long>> GetFutureAsync(int? branchId, int? serviceId)
    {
        return Task.FromResult<IReadOnlyList<long>>(Array.Empty<long>());
    }
}
