using System.Threading.Tasks;

namespace Nabda.Bookings;

public interface ISubscriptionStatus
{
    /// <summary>Whether the clinic's subscription lets it take new bookings now.</summary>
    Task<bool> AllowsBookingAsync(int tenantId);
}
