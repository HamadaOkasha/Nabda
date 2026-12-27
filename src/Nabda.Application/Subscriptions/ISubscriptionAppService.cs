using Abp.Application.Services;
using Nabda.Subscriptions.Dto;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

public interface ISubscriptionAppService : IApplicationService
{
    /// <summary>The clinic's own subscription, also after it has ended.</summary>
    Task<SubscriptionDto> GetAsync();
}
