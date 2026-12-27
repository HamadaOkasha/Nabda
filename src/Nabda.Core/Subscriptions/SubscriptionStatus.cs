using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Timing;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

public class SubscriptionStatus : ISubscriptionStatus, ITransientDependency
{
    private readonly IRepository<Subscription> _subscriptions;

    public SubscriptionStatus(IRepository<Subscription> subscriptions)
    {
        _subscriptions = subscriptions;
    }

    public async Task<bool> AllowsBookingAsync(int tenantId)
    {
        var subscription = await (await _subscriptions.GetAllAsync()).AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId);

        return subscription?.AllowsBooking(EgyptTime.Today(Clock.Now)) == true;
    }
}
