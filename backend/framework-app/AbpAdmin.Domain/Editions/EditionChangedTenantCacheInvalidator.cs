using System;
using System.Threading.Tasks;
using Volo.Abp.Caching;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.EventBus;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Editions;

public class EditionChangedTenantCacheInvalidator :
    ILocalEventHandler<EntityChangedEventData<Edition>>,
    ITransientDependency
{
    private readonly EditionTenantManager _editionTenantManager;
    private readonly IDistributedCache<TenantConfigurationCacheItem> _cache;

    public EditionChangedTenantCacheInvalidator(
        EditionTenantManager editionTenantManager,
        IDistributedCache<TenantConfigurationCacheItem> cache)
    {
        _editionTenantManager = editionTenantManager;
        _cache = cache;
    }

    public virtual async Task HandleEventAsync(EntityChangedEventData<Edition> eventData)
    {
        if (eventData is EntityCreatedEventData<Edition>)
        {
            return;
        }

        var tenants = await _editionTenantManager.GetTenantsInEditionAsync(eventData.Entity.Id);
        foreach (var tenant in tenants)
        {
            await ClearCacheAsync(tenant.Id, tenant.NormalizedName);
        }
    }

    protected virtual async Task ClearCacheAsync(Guid id, string normalizedName)
    {
        await _cache.RemoveManyAsync(new[]
        {
            TenantConfigurationCacheItem.CalculateCacheKey(id, null),
            TenantConfigurationCacheItem.CalculateCacheKey(null, normalizedName),
            TenantConfigurationCacheItem.CalculateCacheKey(id, normalizedName)
        }, considerUow: true);
    }
}
