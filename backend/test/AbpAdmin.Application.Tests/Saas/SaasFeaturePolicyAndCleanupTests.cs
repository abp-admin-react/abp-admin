using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Editions;
using AbpAdmin.Features;
using AbpAdmin.Menus;
using AbpAdmin.Tenants;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Features;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Xunit;

namespace AbpAdmin.Saas;

public interface ITenantDatabaseCreationRecorder
{
    System.Collections.Concurrent.ConcurrentQueue<string> ReceivedConnectionStrings { get; }
}

public abstract class SaasFeaturePolicyAndCleanupTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private const string PlainConnectionString = "Host=localhost;Port=5432;Database=tenant_placeholder;Username=u;Password=p";

    private readonly IFeatureAppService _featureAppService;
    private readonly IFeatureValueRepository _featureValueRepository;
    private readonly IFeatureManagementStore _featureManagementStore;
    private readonly IEditionAppService _editionAppService;
    private readonly AbpAdmin.Tenants.TenantAppService _tenantAppService;
    private readonly ITenantRepository _tenantRepository;
    private readonly TenantManager _tenantManager;
    private readonly MenuManager _menuManager;
    private readonly IRepository<Menu, Guid> _menuRepository;
    private readonly ICurrentTenant _currentTenant;

    protected SaasFeaturePolicyAndCleanupTests()
    {
        _featureAppService = GetRequiredService<IFeatureAppService>();
        _featureValueRepository = GetRequiredService<IFeatureValueRepository>();
        _featureManagementStore = GetRequiredService<IFeatureManagementStore>();
        _editionAppService = GetRequiredService<IEditionAppService>();
        _tenantAppService = (AbpAdmin.Tenants.TenantAppService)GetRequiredService<Volo.Abp.TenantManagement.TenantAppService>();
        _tenantRepository = GetRequiredService<ITenantRepository>();
        _tenantManager = GetRequiredService<TenantManager>();
        _menuManager = GetRequiredService<MenuManager>();
        _menuRepository = GetRequiredService<IRepository<Menu, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private async Task<Guid> CreateTenantAsync()
    {
        return await WithUnitOfWorkAsync(async () =>
        {
            var tenant = await _tenantManager.CreateAsync("t" + Guid.NewGuid().ToString("N")[..12]);
            await _tenantRepository.InsertAsync(tenant);
            return tenant.Id;
        });
    }

    private async Task<Guid> CreateEditionAsync()
    {
        var dto = await _editionAppService.CreateAsync(
            new CreateEditionDto { DisplayName = "e" + Guid.NewGuid().ToString("N")[..8] });
        return dto.Id;
    }

    private Task<List<Volo.Abp.FeatureManagement.FeatureValue>>
        GetFeatureValuesAsync(string providerName, string providerKey)
    {
        return WithUnitOfWorkAsync(() => _featureValueRepository.GetListAsync(providerName, providerKey));
    }

    private async Task Should_Be_Fully_Cleaned_Async(string name, string providerName, string providerKey)
    {
        (await GetFeatureValuesAsync(providerName, providerKey)).ShouldBeEmpty();

        var viaStore = await WithUnitOfWorkAsync(() =>
            _featureManagementStore.GetOrNullAsync(name, providerName, providerKey));
        viaStore.ShouldBeNull("清理后经缓存/仓储都不应再读到该功能值");
    }

    [Fact]
    public async Task Should_Edit_Features_For_Tenant_And_Edition()
    {
        var editionId = await CreateEditionAsync();
        var tenantId = await CreateTenantAsync();

        (await _featureAppService.GetAsync(TenantFeatureValueProvider.ProviderName, tenantId.ToString()))
            .Groups.ShouldNotBeEmpty();
        (await _featureAppService.GetAsync(EditionFeatureValueProvider.ProviderName, editionId.ToString()))
            .Groups.ShouldNotBeEmpty();

        await _featureAppService.UpdateAsync(
            TenantFeatureValueProvider.ProviderName,
            tenantId.ToString(),
            new UpdateFeaturesDto
            {
                Features = new List<UpdateFeatureDto>
                {
                    new UpdateFeatureDto
                    {
                        Name = AbpAdminFeatures.FileManagementStorageQuotaBytes,
                        Value = "1024"
                    }
                }
            });

        var stored = await GetFeatureValuesAsync(TenantFeatureValueProvider.ProviderName, tenantId.ToString());
        stored.ShouldContain(v =>
            v.Name == AbpAdminFeatures.FileManagementStorageQuotaBytes && v.Value == "1024");
    }

    [Fact]
    public async Task Should_Clean_Feature_Values_And_Invalidate_Cache_When_Edition_Deleted()
    {
        var editionId = await CreateEditionAsync();
        const string featureName = AbpAdminFeatures.FileManagementStorageQuotaBytes;

        await _featureManagementStore.SetAsync(
            featureName,
            "2048",
            EditionFeatureValueProvider.ProviderName,
            editionId.ToString());

        var before = await GetFeatureValuesAsync(EditionFeatureValueProvider.ProviderName, editionId.ToString());
        before.ShouldContain(v => v.Name == featureName && v.Value == "2048");

        await _editionAppService.DeleteAsync(editionId, new DeleteEditionInput());

        await Should_Be_Fully_Cleaned_Async(
            featureName, EditionFeatureValueProvider.ProviderName, editionId.ToString());
    }

    [Fact]
    public async Task Should_Cleanup_Feature_Values_And_Menus_When_Tenant_Deleted()
    {
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        var tenantId = await CreateTenantAsync();
        const string featureName = AbpAdminFeatures.FileManagementStorageQuotaBytes;

        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(() => _menuManager.EnsureTenantMenusAsync(tenantId));
            (await _menuRepository.GetListAsync(x => true)).ShouldNotBeEmpty();
        }

        await _featureManagementStore.SetAsync(
            featureName,
            "4096",
            TenantFeatureValueProvider.ProviderName,
            tenantId.ToString());
        var before = await GetFeatureValuesAsync(TenantFeatureValueProvider.ProviderName, tenantId.ToString());
        before.ShouldContain(v => v.Name == featureName && v.Value == "4096");

        await _tenantAppService.DeleteAsync(tenantId);

        await Should_Be_Fully_Cleaned_Async(
            featureName, TenantFeatureValueProvider.ProviderName, tenantId.ToString());

        using (_currentTenant.Change(tenantId))
        {
            var menus = await WithUnitOfWorkAsync(() => _menuRepository.GetListAsync(x => true));
            menus.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Should_Create_And_Migrate_Database_When_Default_ConnectionString_Changed()
    {
        var tenantId = await CreateTenantAsync();

        var fake = GetRequiredService<ITenantDatabaseCreationRecorder>();
        fake.ReceivedConnectionStrings.Clear();

        await _tenantAppService.UpdateDefaultConnectionStringAsync(tenantId, PlainConnectionString);

        fake.ReceivedConnectionStrings.ShouldContain(PlainConnectionString);
    }

    [Fact]
    public async Task Should_Create_And_Migrate_Database_Via_ConnectionStrings_Items_Channel()
    {
        var tenantId = await CreateTenantAsync();
        var fake = GetRequiredService<ITenantDatabaseCreationRecorder>();
        fake.ReceivedConnectionStrings.Clear();

        await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
        {
            Items = { new TenantConnectionStringItemInput { Name = "Default", Value = PlainConnectionString } }
        });

        fake.ReceivedConnectionStrings.ShouldContain(PlainConnectionString);
    }

    [Fact]
    public async Task Should_Not_Create_Database_When_Using_Shared_Database()
    {
        var tenantId = await CreateTenantAsync();
        var fake = GetRequiredService<ITenantDatabaseCreationRecorder>();
        fake.ReceivedConnectionStrings.Clear();

        await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
        {
            UseSharedDatabase = true,
            Items = { new TenantConnectionStringItemInput { Name = "Default", Value = PlainConnectionString } }
        });

        fake.ReceivedConnectionStrings.ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Reject_Mask_Containing_ConnectionString_Value()
    {
        var tenantId = await CreateTenantAsync();
        var bad = "Data Source=x.db" + TenantConnectionStringProtector.Mask;

        var exItems = await Should.ThrowAsync<BusinessException>(async () =>
            await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
            {
                Items = { new TenantConnectionStringItemInput { Name = "Default", Value = bad } }
            }));
        exItems.Code.ShouldBe(AbpAdminDomainErrorCodes.Tenants.InvalidTenantConnectionStringValue);

        var exDefault = await Should.ThrowAsync<BusinessException>(async () =>
            await _tenantAppService.UpdateDefaultConnectionStringAsync(tenantId, bad));
        exDefault.Code.ShouldBe(AbpAdminDomainErrorCodes.Tenants.InvalidTenantConnectionStringValue);

        var tenant = await WithUnitOfWorkAsync(() => _tenantRepository.GetAsync(tenantId));
        tenant.FindDefaultConnectionString().ShouldBeNull();
    }



}
