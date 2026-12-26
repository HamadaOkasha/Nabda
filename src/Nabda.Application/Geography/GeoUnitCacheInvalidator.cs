using Abp.Dependency;
using Abp.Events.Bus.Entities;
using Abp.Events.Bus.Handlers;
using Abp.Runtime.Caching;

namespace Nabda.Geography;

/// <summary>Clears the public list after a change to a geographic unit is committed.</summary>
public class GeoUnitCacheInvalidator : IEventHandler<EntityChangedEventData<GeoUnit>>, ITransientDependency
{
    public const string CacheName = "Nabda.GeoUnits";

    private readonly ICacheManager _cacheManager;

    public GeoUnitCacheInvalidator(ICacheManager cacheManager)
    {
        _cacheManager = cacheManager;
    }

    public void HandleEvent(EntityChangedEventData<GeoUnit> eventData)
    {
        _cacheManager.GetCache(CacheName).Clear();
    }
}
