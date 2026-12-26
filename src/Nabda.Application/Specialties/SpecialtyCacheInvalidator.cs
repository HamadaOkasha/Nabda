using Abp.Dependency;
using Abp.Events.Bus.Entities;
using Abp.Events.Bus.Handlers;
using Abp.Runtime.Caching;

namespace Nabda.Specialties;

/// <summary>Clears the public list after a change to a specialty is committed.</summary>
public class SpecialtyCacheInvalidator : IEventHandler<EntityChangedEventData<Specialty>>, ITransientDependency
{
    public const string CacheName = "Nabda.Specialties";

    private readonly ICacheManager _cacheManager;

    public SpecialtyCacheInvalidator(ICacheManager cacheManager)
    {
        _cacheManager = cacheManager;
    }

    public void HandleEvent(EntityChangedEventData<Specialty> eventData)
    {
        _cacheManager.GetCache(CacheName).Clear();
    }
}
