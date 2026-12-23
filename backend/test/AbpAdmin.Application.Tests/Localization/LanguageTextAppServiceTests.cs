using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Shouldly;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.Validation;
using Xunit;

namespace AbpAdmin.Localization;

public abstract class LanguageTextAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private const string ResourceName = "AbpAdmin";
    private const string CultureName = "zh-Hans";
    private const string TestKey = "Home";
    private const string StaticValue = "首页";

    private readonly ILanguageTextAppService _languageTextAppService;
    private readonly ILanguageTextRepository _languageTextRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly TenantManager _tenantManager;
    private readonly ITenantRepository _tenantRepository;
    private readonly StaticLocalizationTextProvider _staticTextProvider;

    protected LanguageTextAppServiceTests()
    {
        _languageTextAppService = GetRequiredService<ILanguageTextAppService>();
        _languageTextRepository = GetRequiredService<ILanguageTextRepository>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _tenantManager = GetRequiredService<TenantManager>();
        _tenantRepository = GetRequiredService<ITenantRepository>();
        _staticTextProvider = GetRequiredService<StaticLocalizationTextProvider>();
    }

    private string ReadLocalizedValue()
    {
        using var scope = ServiceProvider.CreateScope();
        var localizer = scope.ServiceProvider.GetRequiredService<IStringLocalizer<AbpAdminResource>>();
        return localizer[TestKey].Value;
    }

    private async Task CleanupOverrideAsync(Guid? tenantId)
    {
        using (_currentTenant.Change(tenantId))
        {
            await _languageTextAppService.RestoreToDefaultAsync(ResourceName, CultureName, TestKey);
        }
    }

    [Fact]
    public async Task UpdateAsync_Should_Take_Effect_Through_Localization_Pipeline_Without_Restart()
    {
        var previousCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(CultureName);
        try
        {
            ReadLocalizedValue().ShouldBe(StaticValue);

            await _languageTextAppService.UpdateAsync(new UpdateLanguageTextDto
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Name = TestKey,
                Value = "覆盖后的首页"
            });

            ReadLocalizedValue().ShouldBe("覆盖后的首页");

            await _languageTextAppService.RestoreToDefaultAsync(ResourceName, CultureName, TestKey);

            ReadLocalizedValue().ShouldBe(StaticValue);
            (await _languageTextRepository.FindAsync(null, ResourceName, CultureName, TestKey)).ShouldBeNull();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
            await CleanupOverrideAsync(null);
        }
    }

    [Fact]
    public async Task UpdateAsync_Should_Upsert_Existing_Override()
    {
        try
        {
            await _languageTextAppService.UpdateAsync(new UpdateLanguageTextDto
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Name = TestKey,
                Value = "第一版"
            });

            var updated = await _languageTextAppService.UpdateAsync(new UpdateLanguageTextDto
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Name = TestKey,
                Value = "第二版"
            });
            updated.Value.ShouldBe("第二版");
            updated.IsOverridden.ShouldBeTrue();
            updated.BaseValue.ShouldBeNull();
            updated.Id.ShouldNotBeNull();

            var text = await _languageTextRepository.FindAsync(null, ResourceName, CultureName, TestKey);
            text.ShouldNotBeNull();
            text!.Value.ShouldBe("第二版");

            var list = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Filter = TestKey
            });
            list.Items.Count(x => x.Name == TestKey).ShouldBe(1);
        }
        finally
        {
            await CleanupOverrideAsync(null);
        }
    }

    [Fact]
    public async Task Tenant_Override_Should_Not_Leak_To_Host()
    {
        var tenant = await _tenantManager.CreateAsync($"lang-text-{Guid.NewGuid():N}"[..20]);
        await WithUnitOfWorkAsync(async () =>
        {
            await _tenantRepository.InsertAsync(tenant);
        });

        var previousCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(CultureName);
        try
        {
            await _languageTextAppService.UpdateAsync(new UpdateLanguageTextDto
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Name = TestKey,
                Value = "HOST覆盖值"
            });
            ReadLocalizedValue().ShouldBe("HOST覆盖值");

            using (_currentTenant.Change(tenant.Id))
            {
                ReadLocalizedValue().ShouldBe("HOST覆盖值");

                await _languageTextAppService.UpdateAsync(new UpdateLanguageTextDto
                {
                    ResourceName = ResourceName,
                    CultureName = CultureName,
                    Name = TestKey,
                    Value = "TENANT覆盖值"
                });
                ReadLocalizedValue().ShouldBe("TENANT覆盖值");
            }

            ReadLocalizedValue().ShouldBe("HOST覆盖值");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
            await CleanupOverrideAsync(tenant.Id);
            await CleanupOverrideAsync(null);
        }
    }

    [Fact]
    public async Task GetResourceNamesAsync_Should_Return_Registered_Resources()
    {
        var result = await _languageTextAppService.GetResourceNamesAsync();

        result.Items.ShouldContain(ResourceName);
    }

    [Fact]
    public async Task GetListAsync_Should_Include_Never_Overridden_Static_Keys()
    {
        try
        {
            var list = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Filter = TestKey
            });

            var row = list.Items.Single(x => x.Name == TestKey);
            row.Value.ShouldBe(StaticValue);
            row.IsOverridden.ShouldBeFalse();
            row.Id.ShouldBeNull();
        }
        finally
        {
            await CleanupOverrideAsync(null);
        }
    }

    [Fact]
    public async Task GetListAsync_Should_Provide_Base_Culture_Comparison()
    {
        const string baseKey = "Menu:Home";
        try
        {
            var list = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                BaseCultureName = "en",
                Filter = baseKey
            });

            var row = list.Items.Single(x => x.Name == baseKey);
            row.BaseValue.ShouldBe("Home");
            row.Value.ShouldBe("首页");
        }
        finally
        {
            await CleanupOverrideAsync(null);
        }
    }

    [Fact]
    public async Task GetListAsync_OnlyEmpty_Should_Find_Explicit_Untranslated_Overrides()
    {
        try
        {
            await _languageTextAppService.UpdateAsync(new UpdateLanguageTextDto
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Name = TestKey,
                Value = ""
            });

            var list = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Filter = TestKey,
                OnlyEmpty = true
            });

            var row = list.Items.Single(x => x.Name == TestKey);
            row.Value.ShouldBe("");
            row.IsOverridden.ShouldBeTrue();
        }
        finally
        {
            await CleanupOverrideAsync(null);
        }
    }

    [Fact]
    public async Task GetListAsync_IsOverridden_Should_Follow_Current_Context_Not_Merged_View()
    {
        var tenant = await _tenantManager.CreateAsync($"lang-text-{Guid.NewGuid():N}"[..20]);
        await WithUnitOfWorkAsync(async () =>
        {
            await _tenantRepository.InsertAsync(tenant);
        });

        try
        {
            await _languageTextAppService.UpdateAsync(new UpdateLanguageTextDto
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Name = TestKey,
                Value = "HOST覆盖值"
            });

            var hostList = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Filter = TestKey
            });
            var hostRow = hostList.Items.Single(x => x.Name == TestKey);
            hostRow.Value.ShouldBe("HOST覆盖值");
            hostRow.IsOverridden.ShouldBeTrue();

            using (_currentTenant.Change(tenant.Id))
            {
                var tenantList = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
                {
                    ResourceName = ResourceName,
                    CultureName = CultureName,
                    Filter = TestKey
                });
                var tenantRow = tenantList.Items.Single(x => x.Name == TestKey);
                tenantRow.Value.ShouldBe("HOST覆盖值");
                tenantRow.IsOverridden.ShouldBeFalse();

                await _languageTextAppService.UpdateAsync(new UpdateLanguageTextDto
                {
                    ResourceName = ResourceName,
                    CultureName = CultureName,
                    Name = TestKey,
                    Value = "TENANT覆盖值"
                });

                var tenantListAfter = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
                {
                    ResourceName = ResourceName,
                    CultureName = CultureName,
                    Filter = TestKey
                });
                var tenantRowAfter = tenantListAfter.Items.Single(x => x.Name == TestKey);
                tenantRowAfter.Value.ShouldBe("TENANT覆盖值");
                tenantRowAfter.IsOverridden.ShouldBeTrue();

                await _languageTextAppService.RestoreToDefaultAsync(ResourceName, CultureName, TestKey);

                var tenantRowRestored = (await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
                {
                    ResourceName = ResourceName,
                    CultureName = CultureName,
                    Filter = TestKey
                })).Items.Single(x => x.Name == TestKey);
                tenantRowRestored.Value.ShouldBe("HOST覆盖值");
                tenantRowRestored.IsOverridden.ShouldBeFalse();
            }

            var hostRowAfter = (await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Filter = TestKey
            })).Items.Single(x => x.Name == TestKey);
            hostRowAfter.Value.ShouldBe("HOST覆盖值");
            hostRowAfter.IsOverridden.ShouldBeTrue();
        }
        finally
        {
            await CleanupOverrideAsync(tenant.Id);
            await CleanupOverrideAsync(null);
        }
    }

    [Fact]
    public async Task GetListAsync_Should_Merge_Across_Resources_When_Resource_Omitted()
    {
        try
        {
            await _languageTextAppService.UpdateAsync(new UpdateLanguageTextDto
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Name = TestKey,
                Value = "override-v1"
            });

            var allResources = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
            {
                CultureName = CultureName,
                Filter = TestKey
            });

            var overrideRow = allResources.Items.Single(x =>
                x.ResourceName == ResourceName && x.Name == TestKey);
            overrideRow.Value.ShouldBe("override-v1");
            overrideRow.IsOverridden.ShouldBeTrue();

            allResources.Items.ShouldContain(x => x.ResourceName != ResourceName);

            var singleResource = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Filter = TestKey
            });
            singleResource.TotalCount.ShouldBeLessThan(allResources.TotalCount);
        }
        finally
        {
            await CleanupOverrideAsync(null);
        }
    }

    [Fact]
    public async Task GetListAsync_Should_Reject_Missing_CultureName()
    {
        await Should.ThrowAsync<AbpValidationException>(() =>
            _languageTextAppService.GetListAsync(new GetLanguageTextsInput
            {
                ResourceName = ResourceName
            }));
    }

    [Fact]
    public async Task GetListAsync_Should_Page_The_Merged_Universe_Consistently()
    {
        var full = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
        {
            ResourceName = ResourceName,
            CultureName = CultureName,
            MaxResultCount = 1000
        });
        full.TotalCount.ShouldBeGreaterThan(2);

        var page = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
        {
            ResourceName = ResourceName,
            CultureName = CultureName,
            SkipCount = 1,
            MaxResultCount = 2
        });

        page.TotalCount.ShouldBe(full.TotalCount);
        page.Items.Select(x => (x.Name, x.Value)).ShouldBe(
            full.Items.Skip(1).Take(2).Select(x => (x.Name, x.Value)).ToList());
    }

    [Fact]
    public async Task GetListAsync_Filter_Should_Match_Value_Not_Only_Name()
    {
        var list = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
        {
            ResourceName = ResourceName,
            CultureName = CultureName,
            Filter = StaticValue
        });

        list.Items.ShouldContain(x => x.Name == TestKey && x.Value == StaticValue);
    }

    [Fact]
    public async Task StaticLocalizationTextProvider_Should_Fall_Back_Along_Culture_Chain()
    {
        var texts = await _staticTextProvider.GetTextsAsync(ResourceName, "en-GB");
        texts["Permission:AbpAdmin"].ShouldBe("AbpAdmin");
        texts["Texts:CultureFallbackProbe"].ShouldBe("Specific culture value (en-GB)");
    }

    [Fact]
    public async Task StaticLocalizationTextProvider_Should_Return_Empty_For_Invalid_Culture()
    {
        var texts = await _staticTextProvider.GetTextsAsync(ResourceName, "not-a-culture");
        texts.ShouldBeEmpty();
    }

    [Fact]
    public async Task StaticLocalizationTextProvider_Should_Return_Empty_For_Unknown_Resource()
    {
        var texts = await _staticTextProvider.GetTextsAsync("No-Such-Resource", CultureName);
        texts.ShouldBeEmpty();
    }

    [Fact]
    public async Task StaticLocalizationTextProvider_Should_Exclude_Db_Overrides()
    {
        try
        {
            await _languageTextAppService.UpdateAsync(new UpdateLanguageTextDto
            {
                ResourceName = ResourceName,
                CultureName = CultureName,
                Name = TestKey,
                Value = "覆盖值"
            });

            var texts = await _staticTextProvider.GetTextsAsync(ResourceName, CultureName);
            texts[TestKey].ShouldBe(StaticValue);
        }
        finally
        {
            await CleanupOverrideAsync(null);
        }
    }

    [Fact]
    public async Task GetListAsync_Filter_Should_Be_Case_Insensitive()
    {
        var list = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
        {
            ResourceName = ResourceName,
            CultureName = CultureName,
            Filter = TestKey.ToLowerInvariant()
        });

        list.Items.ShouldContain(x => x.Name == TestKey);
    }

    [Fact]
    public async Task GetListAsync_BaseValue_Should_Fall_Back_To_Resource_Default_Culture()
    {
        var list = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
        {
            ResourceName = ResourceName,
            CultureName = "zh-Hans",
            BaseCultureName = "zh-Hant",
            Filter = "BaseDefaultCultureProbe"
        });

        var row = list.Items.Single(x => x.Name == "Texts:BaseDefaultCultureProbe");
        row.Value.ShouldBe("zh-Hans 原文");
        row.BaseValue.ShouldBe("Default culture value (en)");
    }

    [Fact]
    public async Task GetListAsync_Should_Honor_Whitelisted_Sorting()
    {
        var byValueDesc = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
        {
            ResourceName = ResourceName,
            CultureName = CultureName,
            Sorting = "value desc",
            MaxResultCount = 1000
        });
        var values = byValueDesc.Items.Select(x => x.Value).ToList();
        for (var i = 1; i < values.Count; i++)
        {
            (string.CompareOrdinal(values[i - 1], values[i]) >= 0).ShouldBeTrue();
        }

        var unknownField = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
        {
            ResourceName = ResourceName,
            CultureName = CultureName,
            Sorting = "notASortField desc",
            MaxResultCount = 1000
        });
        var names = unknownField.Items.Select(x => x.Name).ToList();
        for (var i = 1; i < names.Count; i++)
        {
            (string.CompareOrdinal(names[i - 1], names[i]) <= 0).ShouldBeTrue();
        }
    }

    [Fact]
    public async Task Client_Static_Resource_Should_Be_Hidden_And_Rejected_On_Update()
    {
        var names = await _languageTextAppService.GetResourceNamesAsync();
        names.Items.ShouldNotContain("AbpAdminClientErrors");

        var list = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
        {
            CultureName = CultureName,
            MaxResultCount = 20
        });
        list.Items.ShouldNotContain(x => x.ResourceName == "AbpAdminClientErrors");

        var hidden = await _languageTextAppService.GetListAsync(new GetLanguageTextsInput
        {
            ResourceName = "AbpAdminClientErrors",
            CultureName = "en",
            MaxResultCount = 20
        });
        hidden.TotalCount.ShouldBe(0);

        var exception = await Should.ThrowAsync<Volo.Abp.BusinessException>(() =>
            _languageTextAppService.UpdateAsync(new UpdateLanguageTextDto
            {
                ResourceName = "AbpAdminClientErrors",
                CultureName = "en",
                Name = "Unexpected",
                Value = "hacked"
            }));
        exception.Code.ShouldBe(AbpAdmin.AbpAdminDomainErrorCodes.Localization.ClientErrorResourceReadOnly);

        var restore = await Should.ThrowAsync<Volo.Abp.BusinessException>(() =>
            _languageTextAppService.RestoreToDefaultAsync("AbpAdminClientErrors", "en", "Unexpected"));
        restore.Code.ShouldBe(AbpAdmin.AbpAdminDomainErrorCodes.Localization.ClientErrorResourceReadOnly);
    }
}
