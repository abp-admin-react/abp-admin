using System;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Modularity;
using Volo.Abp.TenantManagement;
using Xunit;

namespace AbpAdmin.Tenants;

public abstract class TenantRegionStoreTests<TStartupModule> : AbpAdminDomainTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly ITenantRepository _tenantRepository;
    private readonly TenantManager _tenantManager;

    protected TenantRegionStoreTests()
    {
        _tenantRepository = GetRequiredService<ITenantRepository>();
        _tenantManager = GetRequiredService<TenantManager>();
    }

    [Fact]
    public async Task Should_Roundtrip_Region_Via_Repository()
    {
        var tenantName = "region-tenant-" + Guid.NewGuid().ToString("N")[..8];
        Guid tenantId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var tenant = await _tenantManager.CreateAsync(tenantName);
            tenant.SetRegion("B");
            await _tenantRepository.InsertAsync(tenant);
            tenantId = tenant.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var loaded = await _tenantRepository.FindAsync(tenantId);
            loaded.ShouldNotBeNull();
            loaded.GetRegion().ShouldBe("B");
        });
    }

    [Fact]
    public async Task Should_Fall_Back_To_Default_Region_When_Not_Stamped()
    {
        var tenantName = "default-region-tenant-" + Guid.NewGuid().ToString("N")[..8];
        Tenant tenant = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            tenant = await _tenantManager.CreateAsync(tenantName);
        });

        tenant.GetRegion().ShouldBe(AbpAdminTenantConsts.DefaultRegion);

        tenant.SetRegion("B");
        tenant.GetRegion().ShouldBe("B");
    }
}
