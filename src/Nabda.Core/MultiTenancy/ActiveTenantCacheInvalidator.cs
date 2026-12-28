using Abp.Dependency;
using Abp.Events.Bus.Entities;
using Abp.Events.Bus.Handlers;
using Abp.Runtime.Caching;
using Nabda.Authorization.Users;

namespace Nabda.MultiTenancy;

/// <summary>Closing and reopening a clinic counts from the next request of its users.</summary>
public class ActiveTenantCacheInvalidator : IEventHandler<EntityChangedEventData<Tenant>>, ITransientDependency
{
    private readonly ICacheManager _cacheManager;

    public ActiveTenantCacheInvalidator(ICacheManager cacheManager)
    {
        _cacheManager = cacheManager;
    }

    public void HandleEvent(EntityChangedEventData<Tenant> eventData)
    {
        _cacheManager.GetCache<int, bool>(UserManager.ActiveTenantCacheName).Remove(eventData.Entity.Id);
    }
}
