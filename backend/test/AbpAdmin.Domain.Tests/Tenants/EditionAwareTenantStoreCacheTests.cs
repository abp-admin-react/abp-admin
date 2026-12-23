using System;
using System.Threading.Tasks;
using AbpAdmin.Editions;
using Shouldly;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Xunit;

namespace AbpAdmin.Tenants;

public abstract class EditionAwareTenantStoreCacheTests<TStartupModule> : AbpAdminDomainTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly ITenantStore _tenantStore;
    private readonly ITenantRepository _tenantRepository;
    private readonly TenantManager _tenantManager;
    private readonly IDistributedCache<TenantConfigurationCacheItem> _cache;

    protected EditionAwareTenantStoreCacheTests()
    {
        _tenantStore = GetRequiredService<ITenantStore>();
        _tenantRepository = GetRequiredService<ITenantRepository>();
        _tenantManager = GetRequiredService<TenantManager>();
        _cache = GetRequiredService<IDistributedCache<TenantConfigurationCacheItem>>();
    }

    [Fact]
    public async Task Should_Cache_EditionId_Without_UnitOfWork()
    {
        var editionId = Guid.NewGuid();
        var tenantName = "test-tenant-" + Guid.NewGuid().ToString("N")[..8];
        Guid tenantId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var tenant = await _tenantManager.CreateAsync(tenantName);
            tenant.SetProperty(EditionConsts.TenantEditionPropertyName, editionId.ToString());
            await _tenantRepository.InsertAsync(tenant);
            tenantId = tenant.Id;
        });

        var cacheKey = TenantConfigurationCacheItem.CalculateCacheKey(tenantId, null);
        await _cache.RemoveAsync(cacheKey);

        var tenantConfig = await _tenantStore.FindAsync(tenantId);

        tenantConfig.ShouldNotBeNull();
        tenantConfig.EditionId.ShouldBe(editionId);

        var cachedItem = await _cache.GetAsync(cacheKey);
        cachedItem.ShouldNotBeNull();
        cachedItem.Value.ShouldNotBeNull();
        cachedItem.Value.EditionId.ShouldBe(editionId);

        var cachedConfig = await _tenantStore.FindAsync(tenantId);
        cachedConfig.ShouldNotBeNull();
        cachedConfig.EditionId.ShouldBe(editionId);
    }
}
