using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Roles;
using Volo.Abp.TenantManagement;
using Xunit;

namespace AbpAdmin.Saas;

public abstract class TenantCreationSeedTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly Volo.Abp.TenantManagement.TenantAppService _tenantAppService;
    private readonly IPermissionGrantRepository _permissionGrantRepository;
    private readonly ICurrentTenant _currentTenant;

    protected TenantCreationSeedTests()
    {
        _tenantAppService = GetRequiredService<Volo.Abp.TenantManagement.TenantAppService>();
        _permissionGrantRepository = GetRequiredService<IPermissionGrantRepository>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Should_Grant_Permissions_Without_Duplicates_When_Creating_Tenants()
    {
        var first = await _tenantAppService.CreateAsync(new TenantCreateDto
        {
            Name = "seedfix" + Guid.NewGuid().ToString("N")[..8],
            AdminEmailAddress = "admin1@example.com",
            AdminPassword = "1q2w3E*"
        });
        var second = await _tenantAppService.CreateAsync(new TenantCreateDto
        {
            Name = "seedfix" + Guid.NewGuid().ToString("N")[..8],
            AdminEmailAddress = "admin2@example.com",
            AdminPassword = "1q2w3E*"
        });

        var firstGrants = await GetTenantGrantsAsync(first.Id);
        var secondGrants = await GetTenantGrantsAsync(second.Id);

        firstGrants.Count.ShouldBeGreaterThan(0);
        secondGrants.Count.ShouldBe(firstGrants.Count);

        foreach (var grants in new[] { firstGrants, secondGrants })
        {
            grants.GroupBy(x => (x.Name, x.ProviderName, x.ProviderKey))
                .ShouldAllBe(group => group.Count() == 1);
        }

        using (_currentTenant.Change(first.Id))
        {
            var grants = firstGrants.Where(g => g.ProviderName == "R" && g.ProviderKey == AbpRoleConsts.AdminRoleName).ToList();
            grants.ShouldContain(g => g.Name == IdentityPermissions.Roles.ManagePermissions);
            await WithUnitOfWorkAsync(() => _permissionGrantRepository.DeleteManyAsync(grants, autoSave: true));
            await GetRequiredService<IDataSeeder>().SeedAsync(new DataSeedContext(first.Id)
                .WithProperty(DataSeederExtensions.SeedInSeparateUow, true)
                .WithProperty(DataSeederExtensions.SeedInSeparateUowRequiresNew, true));
        }
        (await GetTenantGrantsAsync(first.Id)).Select(g => (g.ProviderName, g.ProviderKey, g.Name))
            .ShouldBe(firstGrants.Select(g => (g.ProviderName, g.ProviderKey, g.Name)), ignoreOrder: true);
        (await GetTenantGrantsAsync(second.Id)).Select(g => g.Id).ShouldBe(secondGrants.Select(g => g.Id), ignoreOrder: true);
    }

    private async Task<List<PermissionGrant>> GetTenantGrantsAsync(Guid tenantId)
    {
        using (_currentTenant.Change(tenantId))
        {
            return await WithUnitOfWorkAsync(() => _permissionGrantRepository.GetListAsync());
        }
    }
}
