using Abp.Dependency;
using Abp.Events.Bus.Entities;
using Abp.Events.Bus.Handlers;
using Abp.Runtime.Caching;

namespace Nabda.Authorization.Users;

/// <summary>Disabling, deleting and reactivating an account count from the next request.</summary>
public class ActiveUserCacheInvalidator : IEventHandler<EntityChangedEventData<User>>, ITransientDependency
{
    private readonly ICacheManager _cacheManager;

    public ActiveUserCacheInvalidator(ICacheManager cacheManager)
    {
        _cacheManager = cacheManager;
    }

    public void HandleEvent(EntityChangedEventData<User> eventData)
    {
        _cacheManager.GetCache<string, bool>(UserManager.ActiveCacheName)
            .Remove(UserManager.ActiveCacheKey(eventData.Entity.Id, eventData.Entity.TenantId));
    }
}
