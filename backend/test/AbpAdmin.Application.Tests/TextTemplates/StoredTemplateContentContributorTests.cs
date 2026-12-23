using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.TextTemplating;
using Xunit;

namespace AbpAdmin.TextTemplates;

public abstract class StoredTemplateContentContributorTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly ITextTemplateAppService _templateAppService;
    private readonly ITemplateRenderer _templateRenderer;
    private readonly ITemplateContentProvider _templateContentProvider;
    private readonly ITemplateDefinitionManager _templateDefinitionManager;
    private readonly IRepository<TextTemplateContent, Guid> _contentRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly TenantManager _tenantManager;
    private readonly ITenantRepository _tenantRepository;

    protected StoredTemplateContentContributorTests()
    {
        _templateAppService = GetRequiredService<ITextTemplateAppService>();
        _templateRenderer = GetRequiredService<ITemplateRenderer>();
        _templateContentProvider = GetRequiredService<ITemplateContentProvider>();
        _templateDefinitionManager = GetRequiredService<ITemplateDefinitionManager>();
        _contentRepository = GetRequiredService<IRepository<TextTemplateContent, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _tenantManager = GetRequiredService<TenantManager>();
        _tenantRepository = GetRequiredService<ITenantRepository>();
    }

    private Task<string> RenderAsync(string name, string? cultureName = null, object? model = null)
    {
        return WithUnitOfWorkAsync(async () =>
            await _templateRenderer.RenderAsync(name, model, cultureName));
    }

    private Task UpdateContentAsync(string name, string? cultureName, string content)
    {
        return _templateAppService.UpdateAsync(new UpdateTextTemplateDto
        {
            Name = name,
            CultureName = cultureName,
            Content = content
        });
    }

    private Task RestoreAsync(string name, string? cultureName = null)
    {
        return _templateAppService.RestoreToDefaultAsync(new RestoreTextTemplateToDefaultInput
        {
            Name = name,
            CultureName = cultureName
        });
    }

    [Fact]
    public async Task Database_Override_Should_Be_Used_By_TemplateRenderer()
    {
        var name = TestTemplateDefinitionProvider.StoreOverride;
        try
        {
            await UpdateContentAsync(name, null, "数据库覆盖内容：{{ model.name }}");

            var rendered = await RenderAsync(name, model: new { name = "世界" });

            rendered.ShouldBe("数据库覆盖内容：世界");
        }
        finally
        {
            await RestoreAsync(name);
        }
    }

    [Fact]
    public async Task Culture_Fallback_Should_Be_Requested_Then_Parent_Then_Invariant()
    {
        var name = TestTemplateDefinitionProvider.CultureFallback;
        try
        {
            await UpdateContentAsync(name, null, "文化无关：{{ model.name }}");
            await UpdateContentAsync(name, "zh-Hans", "简体中文：{{ model.name }}");

            (await RenderAsync(name, cultureName: "zh-Hans-CN", model: new { name = "甲" }))
                .ShouldBe("简体中文：甲");

            (await RenderAsync(name, cultureName: "zh-Hans", model: new { name = "乙" }))
                .ShouldBe("简体中文：乙");

            (await RenderAsync(name, cultureName: "fr", model: new { name = "丙" }))
                .ShouldBe("文化无关：丙");
        }
        finally
        {
            await RestoreAsync(name);
        }
    }

    [Fact]
    public async Task Tenant_Override_Should_Not_Affect_Host_And_Vice_Versa()
    {
        var name = TestTemplateDefinitionProvider.TenantIsolation;
        var tenant = await _tenantManager.CreateAsync($"tpl-test-{Guid.NewGuid():N}"[..20]);
        await WithUnitOfWorkAsync(async () =>
        {
            await _tenantRepository.InsertAsync(tenant);
        });

        try
        {
            await UpdateContentAsync(name, null, "HOST内容");
            (await RenderAsync(name)).ShouldBe("HOST内容");

            using (_currentTenant.Change(tenant.Id))
            {
                await UpdateContentAsync(name, null, "TENANT内容");
                (await RenderAsync(name)).ShouldBe("TENANT内容");
            }

            (await RenderAsync(name)).ShouldBe("HOST内容");
        }
        finally
        {
            using (_currentTenant.Change(tenant.Id))
            {
                await RestoreAsync(name);
            }
            await RestoreAsync(name);
        }
    }

    [Fact]
    public async Task RestoreToDefault_Should_Delete_Record_And_Clear_Cache()
    {
        var name = TestTemplateDefinitionProvider.RestoreDefault;

        await UpdateContentAsync(name, null, "覆盖内容");

        (await RenderAsync(name)).ShouldBe("覆盖内容");

        await RestoreAsync(name);

        var remaining = await WithUnitOfWorkAsync(async () =>
        {
            var queryable = await _contentRepository.GetQueryableAsync();
            return await _contentRepository.AsyncExecuter.CountAsync(
                queryable.Where(x => x.TenantId == null && x.Name == name));
        });
        remaining.ShouldBe(0);

        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await _templateDefinitionManager.GetAsync(name);
            (await _templateContentProvider.GetContentOrNullAsync(definition, cultureName: null))
                .ShouldBeNull();
        });
    }

    [Fact]
    public async Task Update_Should_Invalidate_Cache_So_Next_Render_Uses_New_Content()
    {
        var name = TestTemplateDefinitionProvider.CacheInvalidation;
        try
        {
            await UpdateContentAsync(name, null, "V1");
            (await RenderAsync(name)).ShouldBe("V1");

            await UpdateContentAsync(name, null, "V2");

            (await RenderAsync(name)).ShouldBe("V2");
        }
        finally
        {
            await RestoreAsync(name);
        }
    }

    [Fact]
    public async Task Update_Should_Invalidate_Cache_For_Cultures_Outside_Common_List()
    {
        var name = TestTemplateDefinitionProvider.CacheInvalidation;
        try
        {
            await UpdateContentAsync(name, null, "COMMON-V1");
            (await RenderAsync(name, cultureName: "fr")).ShouldBe("COMMON-V1");

            await UpdateContentAsync(name, null, "COMMON-V2");

            (await RenderAsync(name, cultureName: "fr")).ShouldBe("COMMON-V2");
        }
        finally
        {
            await RestoreAsync(name);
        }
    }
}
