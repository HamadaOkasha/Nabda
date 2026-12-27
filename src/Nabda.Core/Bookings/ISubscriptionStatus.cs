using Abp.Dependency;
using System.Threading.Tasks;

namespace Nabda.Bookings;

public interface ISubscriptionStatus
{
    /// <summary>Whether the clinic's subscription lets it take new bookings now.</summary>
    Task<bool> AllowsBookingAsync(int tenantId);
}

/// <summary>PHASE 9: delete. There are no subscriptions yet, so no clinic can take a booking.</summary>
public class NoSubscriptionStatus : ISubscriptionStatus, ITransientDependency
{
    public Task<bool> AllowsBookingAsync(int tenantId) => Task.FromResult(false);
}
