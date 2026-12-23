using System;
using System.Threading.Tasks;
using AbpAdmin.Editions;
using JetBrains.Annotations;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.ObjectMapping;
using Volo.Abp.TenantManagement;

namespace AbpAdmin.Tenants;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(ITenantStore), typeof(TenantStore))]
public class EditionAwareTenantStore : TenantStore
{
    private readonly TenantConnectionStringProtector _connectionStringProtector;

    public EditionAwareTenantStore(
        ITenantRepository tenantRepository,
        IObjectMapper<AbpTenantManagementDomainModule> objectMapper,
        ICurrentTenant currentTenant,
        IDistributedCache<TenantConfigurationCacheItem> cache,
        TenantConnectionStringProtector connectionStringProtector)
        : base(tenantRepository, objectMapper, currentTenant, cache)
    {
        _connectionStringProtector = connectionStringProtector;
    }

    protected override async Task<TenantConfigurationCacheItem> SetCacheAsync(
        string cacheKey,
        [CanBeNull] Tenant tenant)
    {
        var cacheItem = BuildCacheItem(tenant);
        await Cache.SetAsync(cacheKey, cacheItem, considerUow: true);
        return cacheItem;
    }

    [Obsolete]
    protected override TenantConfigurationCacheItem SetCache(string cacheKey, [CanBeNull] Tenant tenant)
    {
        var cacheItem = BuildCacheItem(tenant);
        Cache.Set(cacheKey, cacheItem, considerUow: true);
        return cacheItem;
    }

    private TenantConfigurationCacheItem BuildCacheItem([CanBeNull] Tenant tenant)
    {
        var configuration = tenant != null ? ObjectMapper.Map<Tenant, TenantConfiguration>(tenant) : null;
        ApplyEdition(configuration, tenant);
        DecryptConnectionStrings(configuration);
        return new TenantConfigurationCacheItem(configuration);
    }

    private static void ApplyEdition(TenantConfiguration? configuration, Tenant? tenant)
    {
        if (configuration == null || tenant == null)
        {
            return;
        }

        if (!tenant.ExtraProperties.TryGetValue(EditionConsts.TenantEditionPropertyName, out var value) ||
            !Guid.TryParse(value?.ToString(), out var editionId))
        {
            return;
        }

        var endDate = tenant.GetProperty<DateTime?>(AbpAdminTenantConsts.EditionEndDateUtcPropertyName);
        if (endDate.HasValue && endDate.Value < DateTime.UtcNow)
        {
            return;
        }

        configuration.EditionId = editionId;
    }

    private void DecryptConnectionStrings(TenantConfiguration? configuration)
    {
        if (configuration?.ConnectionStrings == null)
        {
            return;
        }

        foreach (var pair in configuration.ConnectionStrings)
        {
            if (pair.Value != null)
            {
                configuration.ConnectionStrings[pair.Key] = _connectionStringProtector.DecryptOrPlain(pair.Value);
            }
        }
    }
}
