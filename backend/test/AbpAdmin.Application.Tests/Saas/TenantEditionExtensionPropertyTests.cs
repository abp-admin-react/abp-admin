using System;
using System.Linq;
using AbpAdmin.Grids;
using System.Threading.Tasks;
using AbpAdmin.Editions;
using Shouldly;
using Volo.Abp.Modularity;
using Volo.Abp.Uow;
using Volo.Abp.TenantManagement;
using Xunit;
using TenantAppService = AbpAdmin.Tenants.TenantAppService;

namespace AbpAdmin.Saas;

public abstract class TenantEditionExtensionPropertyTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IEditionAppService _editionAppService;
    private readonly TenantAppService _tenantAppService;
    private readonly ITenantRepository _tenantRepository;
    private readonly ITenantManager _tenantManager;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    protected TenantEditionExtensionPropertyTests()
    {
        _editionAppService = GetRequiredService<IEditionAppService>();
        _tenantAppService = GetRequiredService<TenantAppService>();
        _tenantRepository = GetRequiredService<ITenantRepository>();
        _tenantManager = GetRequiredService<ITenantManager>();
        _unitOfWorkManager = GetRequiredService<IUnitOfWorkManager>();
    }

    [Fact]
    public async Task SetTenantEdition_Should_Roundtrip_Via_TenantDto_ExtraProperties()
    {
        var edition = await _editionAppService.CreateAsync(
            new CreateEditionDto { DisplayName = "ext-prop-edition" });

        Guid tenantId;
        using (var uow = _unitOfWorkManager.Begin())
        {
            var tenant = await _tenantRepository.InsertAsync(
                await _tenantManager.CreateAsync("ext-prop-tenant"), autoSave: true);
            tenantId = tenant.Id;
            await uow.CompleteAsync();
        }

        await _editionAppService.SetTenantEditionAsync(tenantId, edition.Id);

        var dto = await _tenantAppService.GetAsync(tenantId);
        dto.ExtraProperties.ShouldContainKey(EditionConsts.TenantEditionPropertyName);
        dto.ExtraProperties[EditionConsts.TenantEditionPropertyName]!
            .ToString()!.ToLowerInvariant()
            .ShouldBe(edition.Id.ToString().ToLowerInvariant());

        var grid = await _tenantAppService.QueryAsync(new GridQueryInput
        {
            Keyword = "EXT-PROP-EDITION",
            Filters = [new() { Field = "id", Conditions = [new() { Op = "eq", Value = tenantId.ToString() }] }],
            Sort = [new() { Field = "activationState", Direction = "asc" }, new() { Field = "editionEnd", Direction = "desc" }]
        });
        grid.TotalCount.ShouldBe(1);
        grid.Items.Single().Id.ShouldBe(tenantId);
    }
}
