using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Editions;
using AbpAdmin.Identity;
using AbpAdmin.Menus;
using Volo.Abp.Identity;
using AbpAdmin.OperationLogs;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Tenants;

public abstract class TenantPackageAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly ITenantPackageAppService _packageAppService;
    private readonly IMenuAppService _menuAppService;
    private readonly IRepository<TenantPackage, Guid> _packageRepository;
    private readonly IRepository<Menu, Guid> _menuRepository;
    private readonly MenuManager _menuManager;
    private readonly IDataFilter _dataFilter;
    private readonly ICurrentTenant _currentTenant;

    protected TenantPackageAppServiceTests()
    {
        _packageAppService = GetRequiredService<ITenantPackageAppService>();
        _menuAppService = GetRequiredService<IMenuAppService>();
        _packageRepository = GetRequiredService<IRepository<TenantPackage, Guid>>();
        _menuRepository = GetRequiredService<IRepository<Menu, Guid>>();
        _menuManager = GetRequiredService<MenuManager>();
        _dataFilter = GetRequiredService<IDataFilter>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private async Task CleanAsync()
    {
        using (_dataFilter.Disable<IMultiTenant>())
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _menuRepository.DeleteAsync(x => x.TenantId != null);
                await _menuRepository.DeleteAsync(x => true);
            });
        }

        await WithUnitOfWorkAsync(() => _packageRepository.DeleteAsync(_ => true));
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
    }

    [Fact]
    public async Task Reset_and_package_assignment_must_rollback_with_the_outer_transaction()
    {
        await CleanAsync();
        var tenant = await GetRequiredService<Volo.Abp.TenantManagement.ITenantManager>().CreateAsync("reset-rollback");
        var tenants = GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>();
        var service = GetRequiredService<TenantAppService>();
        await WithUnitOfWorkAsync(() => tenants.InsertAsync(tenant));
        var template = await _menuRepository.GetAsync(menu => menu.Path == "/administration/identity/users");
        var package = await _packageAppService.CreateAsync(new() { Name = "仅员工" });
        await _packageAppService.UpdateMenuSelectionAsync(package.Id, new() { MenuIds = [template.Id] });
        using (_currentTenant.Change(tenant.Id))
            await WithUnitOfWorkAsync(() => _menuManager.EnsureTenantMenusAsync(tenant.Id));
        var preview = await service.PreviewPackageAsync(tenant.Id, new() { PackageId = package.Id });
        var before = await MenuIdsAsync();
        before.Length.ShouldBeGreaterThan(2);

        using (var transaction = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true))
        {
            await service.ApplyPackageAsync(tenant.Id, new() { PackageId = package.Id, PreviewStamp = preview.PreviewStamp });
            await transaction.RollbackAsync();
        }

        (await tenants.GetAsync(tenant.Id)).ExtraProperties.ShouldNotContainKey(AbpAdminTenantConsts.PackageIdPropertyName);
        (await MenuIdsAsync()).ShouldBe(before);

        async Task<Guid[]> MenuIdsAsync()
        {
            using var scope = _currentTenant.Change(tenant.Id);
            return (await _menuRepository.GetListAsync()).Select(menu => menu.Id).Order().ToArray();
        }
    }

    [Fact]
    public async Task Tenant_general_edit_cannot_replace_the_assigned_edition_through_extra_properties()
    {
        var service = GetRequiredService<TenantAppService>();
        var tenant = await service.CreateAsync(new()
        {
            Name = "edit-guard", AdminEmailAddress = "edit-guard@example.test", AdminPassword = "Demo.1q2w3E*"
        });
        var update = new Volo.Abp.TenantManagement.TenantUpdateDto { Name = tenant.Name, ConcurrencyStamp = tenant.ConcurrencyStamp };
        var tenants = GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>();
        (await tenants.GetAsync(tenant.Id)).GetProperty<string>(EditionConsts.TenantEditionPropertyName).ShouldBeNull();
        update.ExtraProperties[EditionConsts.TenantEditionPropertyName] = Guid.NewGuid();
        await Should.ThrowAsync<Volo.Abp.Validation.AbpValidationException>(() => service.UpdateAsync(tenant.Id, update));
        (await tenants.GetAsync(tenant.Id)).GetProperty<string>(EditionConsts.TenantEditionPropertyName).ShouldBeNull();
        var create = new CreateTenantWithOptionsDto
        {
            Name = "create-guard", AdminEmailAddress = "create-guard@example.test", AdminPassword = "Demo.1q2w3E*"
        };
        create.ExtraProperties[AbpAdminTenantConsts.EditionEndDateUtcPropertyName] = DateTime.UtcNow;
        await Should.ThrowAsync<Volo.Abp.Validation.AbpValidationException>(() => service.CreateWithOptionsAsync(create));
        (await tenants.FindByNameAsync(create.Name.ToUpperInvariant())).ShouldBeNull();
    }

    [Fact]
    public async Task Applying_a_stale_or_replayed_preview_preserves_the_confirmed_menu_and_source()
    {
        await CleanAsync();
        var service = GetRequiredService<TenantAppService>();
        var tenants = GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>();
        var tenant = await GetRequiredService<Volo.Abp.TenantManagement.ITenantManager>().CreateAsync("preview-scope");
        await WithUnitOfWorkAsync(() => tenants.InsertAsync(tenant));
        var first = await _menuRepository.GetAsync(m => m.Path == "/administration/identity/users");
        var second = await _menuRepository.GetAsync(m => m.Path == "/system/server-monitor");
        var package = await _packageAppService.CreateAsync(new() { Name = "菜单变化" });
        await _packageAppService.UpdateMenuSelectionAsync(package.Id, new() { MenuIds = [first.Id] });
        var preview = await service.PreviewPackageAsync(tenant.Id, new() { PackageId = package.Id });
        var input = new ApplyTenantPackageDto { PackageId = package.Id, PreviewStamp = preview.PreviewStamp };
        await _packageAppService.UpdateMenuSelectionAsync(package.Id, new() { MenuIds = [second.Id] });
        var stale = await Should.ThrowAsync<BusinessException>(() => service.ApplyPackageAsync(tenant.Id, input));
        stale.Code.ShouldBe(ClientErrorCodes.Conflict);
        (await tenants.GetAsync(tenant.Id)).ExtraProperties.ShouldNotContainKey(AbpAdminTenantConsts.PackageIdPropertyName);
        using (_currentTenant.Change(tenant.Id))
            (await _menuRepository.GetCountAsync()).ShouldBe(0);

        using (var outer = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true))
        {
            var conflict = await Should.ThrowAsync<BusinessException>(() => service.ApplyPackageAsync(tenant.Id, input));
            conflict.Code.ShouldBe(ClientErrorCodes.Conflict);
            await outer.CompleteAsync();
        }
        (await tenants.GetAsync(tenant.Id)).ExtraProperties.ShouldNotContainKey(AbpAdminTenantConsts.PackageIdPropertyName);

        input.PreviewStamp = (await service.PreviewPackageAsync(tenant.Id, new() { PackageId = package.Id })).PreviewStamp;
        await service.ApplyPackageAsync(tenant.Id, input);
        var replay = await Should.ThrowAsync<BusinessException>(() => service.ApplyPackageAsync(tenant.Id, input));
        replay.Code.ShouldBe(ClientErrorCodes.Conflict);
        using (_currentTenant.Change(tenant.Id))
        {
            (await _menuRepository.GetListAsync()).Select(m => m.Path).ShouldContain(second.Path);
            var denied = await Should.ThrowAsync<BusinessException>(() => service.ApplyPackageAsync(tenant.Id, input));
            denied.Code.ShouldBe(AbpAdminDomainErrorCodes.HostSideOnly);
        }
    }

    [Fact]
    public async Task Empty_menu_tree_with_a_missing_package_must_not_expand_to_full_navigation()
    {
        await CleanAsync();
        var tenant = await GetRequiredService<Volo.Abp.TenantManagement.ITenantManager>().CreateAsync("missing-package");
        tenant.SetProperty(AbpAdminTenantConsts.PackageIdPropertyName, Guid.NewGuid().ToString());
        var tenants = GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>();
        await WithUnitOfWorkAsync(() => tenants.InsertAsync(tenant));
        using var scope = _currentTenant.Change(tenant.Id);
        var error = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _menuManager.EnsureTenantMenusAsync(tenant.Id)));
        error.Code.ShouldBe(AbpAdminDomainErrorCodes.TenantPackages.TenantPackageNotFound);
        (await _menuRepository.GetCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Subscription_changes_together_rejects_stale_or_missing_editions_and_preserves_unedited_fields()
    {
        var service = GetRequiredService<TenantAppService>();
        var tenants = GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>();
        var edition = await GetRequiredService<IEditionAppService>().CreateAsync(new() { DisplayName = $"续期-{Guid.NewGuid():N}" });
        var created = await service.CreateAsync(new()
        {
            Name = $"renew-{Guid.NewGuid():N}",
            AdminEmailAddress = $"renew-{Guid.NewGuid():N}@example.test",
            AdminPassword = "Demo.1q2w3E*"
        });
        var row = (await service.QueryAsync(new() { Keyword = created.Name })).Items.Single();
        var input = new UpdateTenantSubscriptionDto
        {
            ConcurrencyStamp = row.ConcurrencyStamp,
            ChangeEdition = true, EditionId = edition.Id,
            ChangeExpiry = true, EditionEndDateUtc = DateTimeOffset.Parse("2030-08-01T08:00:00+08:00")
        };
        await service.UpdateSubscriptionAsync(row.Id, input);
        var updated = await tenants.GetAsync(row.Id);
        updated.GetProperty<string>(EditionConsts.TenantEditionPropertyName).ShouldBe(edition.Id.ToString());
        updated.GetProperty<DateTime?>(AbpAdminTenantConsts.EditionEndDateUtcPropertyName)
            .ShouldBe(input.EditionEndDateUtc.Value.UtcDateTime);

        input.EditionEndDateUtc = null;
        var stale = await Should.ThrowAsync<BusinessException>(() => service.UpdateSubscriptionAsync(row.Id, input));
        stale.Code.ShouldBe(ClientErrorCodes.Conflict);
        (await tenants.GetAsync(row.Id)).ConcurrencyStamp.ShouldBe(updated.ConcurrencyStamp);
        input.ConcurrencyStamp = updated.ConcurrencyStamp;
        input.EditionId = Guid.NewGuid();
        await Should.ThrowAsync<Volo.Abp.Domain.Entities.EntityNotFoundException>(() => service.UpdateSubscriptionAsync(row.Id, input));
        (await tenants.GetAsync(row.Id)).GetProperty<DateTime?>(AbpAdminTenantConsts.EditionEndDateUtcPropertyName)
            .ShouldNotBeNull();

        input.ChangeEdition = false;
        await service.UpdateSubscriptionAsync(row.Id, input);
        var renewed = await tenants.GetAsync(row.Id);
        renewed.GetProperty<string>(EditionConsts.TenantEditionPropertyName).ShouldBe(edition.Id.ToString());
        renewed.GetProperty<DateTime?>(AbpAdminTenantConsts.EditionEndDateUtcPropertyName).ShouldBeNull();

        input.ConcurrencyStamp = renewed.ConcurrencyStamp;
        input.ChangeEdition = true;
        input.ChangeExpiry = false;
        input.EditionId = null;
        input.EditionEndDateUtc = DateTimeOffset.UtcNow;
        await service.UpdateSubscriptionAsync(row.Id, input);
        var cleared = await tenants.GetAsync(row.Id);
        cleared.GetProperty<string>(EditionConsts.TenantEditionPropertyName).ShouldBeNull();
        cleared.GetProperty<DateTime?>(AbpAdminTenantConsts.EditionEndDateUtcPropertyName).ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Tenant_setup_commits_or_rolls_back_edition_admin_and_menus(bool danglingMenu)
    {
        await CleanAsync();
        var service = GetRequiredService<TenantAppService>();
        var tenants = GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>();
        var users = GetRequiredService<IRepository<IdentityUser, Guid>>();
        var employees = GetRequiredService<IRepository<EmployeeAccess, Guid>>();
        var edition = await GetRequiredService<IEditionAppService>().CreateAsync(new() { DisplayName = $"测试版-{Guid.NewGuid():N}" });
        var package = new TenantPackage(Guid.NewGuid(), "入职套餐");
        var template = await _menuRepository.GetAsync(x => x.Path == "/administration/identity/users");
        package.SetMenus([danglingMenu ? Guid.NewGuid() : template.Id], GetRequiredService<Volo.Abp.Guids.IGuidGenerator>());
        await WithUnitOfWorkAsync(() => _packageRepository.InsertAsync(package));
        var input = new CreateTenantWithOptionsDto
        {
            Name = $"setup-{Guid.NewGuid():N}",
            AdminEmailAddress = $"setup-{Guid.NewGuid():N}@example.test",
            AdminPassword = "Demo.1q2w3E*",
            PackageId = package.Id,
            EditionId = edition.Id
        };
        if (danglingMenu)
        {
            async Task<(long Users, long Employees, long Roles, long Menus)> CountsAsync()
            {
                using var allTenants = _dataFilter.Disable<IMultiTenant>();
                return (await users.GetCountAsync(), await employees.GetCountAsync(),
                    await GetRequiredService<IRepository<IdentityRole, Guid>>().GetCountAsync(),
                    await _menuRepository.GetCountAsync());
            }

            var before = await CountsAsync();
            var failure = await Should.ThrowAsync<BusinessException>(() => service.CreateWithOptionsAsync(input));
            failure.Code.ShouldBe(AbpAdminDomainErrorCodes.Menus.PackageMenusDangling);
            (await tenants.FindByNameAsync(input.Name.ToUpperInvariant())).ShouldBeNull();
            (await CountsAsync()).ShouldBe(before);
            return;
        }

        var result = await service.CreateWithOptionsAsync(input);
        var tenant = await tenants.GetAsync(result.Id);
        var query = await service.QueryAsync(new() { Keyword = package.Name });
        query.Items.Single(r => r.Id == result.Id).ExtraProperties["PackageName"].ShouldBe(package.Name);
        tenant.GetProperty<string>(AbpAdminTenantConsts.PackageIdPropertyName).ShouldBe(package.Id.ToString());
        tenant.GetProperty<string>(EditionConsts.TenantEditionPropertyName).ShouldBe(edition.Id.ToString());
        using (_currentTenant.Change(tenant.Id))
        {
            var admin = await users.GetAsync(user => user.Email == input.AdminEmailAddress);
            (await employees.GetAsync(admin.Id)).IsEnabled.ShouldBeTrue();
            var menus = await _menuRepository.GetListAsync();
            menus.Select(m => m.Path).Order().ShouldBe(["/administration/identity", "/administration/identity/users"]);
        }
    }

    [Fact]
    public async Task Crud_And_Name_Unique()
    {
        await CleanAsync();
        var created = await _packageAppService.CreateAsync(new TenantPackageCreateDto
        {
            Name = "基础版",
            Remark = "测试套餐"
        });
        created.Name.ShouldBe("基础版");

        await Should.ThrowAsync<BusinessException>(async () =>
        {
            await _packageAppService.CreateAsync(new TenantPackageCreateDto { Name = "基础版" });
        });

        var updated = await _packageAppService.UpdateAsync(created.Id, new TenantPackageUpdateDto
        {
            Name = "标准版"
        });
        updated.Name.ShouldBe("标准版");

        var list = await _packageAppService.GetListAsync(new TenantPackageListInput { Filter = "标准" });
        list.TotalCount.ShouldBe(1);

        await _packageAppService.DeleteAsync(created.Id);
        (await _packageRepository.GetCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Lookup_searches_the_full_catalogue_before_paging()
    {
        await CleanAsync();
        var items = Enumerable.Range(1, 100).Select(i => new TenantPackage(Guid.NewGuid(), $"A{i:D3}", null)).ToList();
        var last = new TenantPackage(Guid.NewGuid(), "Z-Late", null);
        items.Add(last);
        await WithUnitOfWorkAsync(() => _packageRepository.InsertManyAsync(items));
        var first = await _packageAppService.GetListAsync(new() { MaxResultCount = 100 });
        first.TotalCount.ShouldBe(101);
        first.Items.ShouldNotContain(item => item.Id == last.Id);
        var filtered = await _packageAppService.GetListAsync(new() { Filter = " late " });
        filtered.Items.ShouldHaveSingleItem().Id.ShouldBe(last.Id);
    }

    [Fact]
    public async Task Menu_Selection_Roundtrip_And_Invalid_Id_Rejected()
    {
        await CleanAsync();
        var package = await _packageAppService.CreateAsync(new TenantPackageCreateDto { Name = "选择套餐" });

        List<Menu> template;
        using (_dataFilter.Disable<IMultiTenant>())
        {
            template = await _menuRepository.GetListAsync(x => x.TenantId == null);
        }

        var usersNode = template.First(x => x.Path == "/administration/identity/users");
        var serverMonitor = template.First(x => x.Path == "/system/server-monitor");
        await _packageAppService.UpdateMenuSelectionAsync(package.Id, new UpdateTenantPackageMenusDto
        {
            MenuIds = new List<Guid> { serverMonitor.Id, usersNode.Id }
        });

        var selection = await _packageAppService.GetMenuSelectionAsync(package.Id);
        selection.CheckedMenuIds.Count.ShouldBe(2);

        var options = await _packageAppService.GetListAsync(new() { Filter = "选择" });
        options.Items.ShouldHaveSingleItem().MenuCount.ShouldBe(2);
        var grid = await _packageAppService.QueryAsync(new()
        {
            Filters = [new() { Field = "menuCount", Conditions = [new() { Op = "eq", Value = "2" }] }]
        });
        grid.Items.ShouldHaveSingleItem().Id.ShouldBe(package.Id);

        await Should.ThrowAsync<BusinessException>(async () =>
        {
            await _packageAppService.UpdateMenuSelectionAsync(package.Id, new UpdateTenantPackageMenusDto
            {
                MenuIds = new List<Guid> { Guid.NewGuid() }
            });
        });
    }

    [Fact]
    public async Task Apply_Package_Filters_Tenant_Menu_Tree()
    {
        await CleanAsync();
        var package = await _packageAppService.CreateAsync(new TenantPackageCreateDto { Name = "受限套餐" });

        List<Menu> template;
        using (_dataFilter.Disable<IMultiTenant>())
        {
            template = await _menuRepository.GetListAsync(x => x.TenantId == null);
        }

        var serverMonitor = template.First(x => x.Path == "/system/server-monitor");
        var usersNode = template.First(x => x.Path == "/administration/identity/users");
        await _packageAppService.UpdateMenuSelectionAsync(package.Id, new UpdateTenantPackageMenusDto
        {
            MenuIds = new List<Guid> { serverMonitor.Id, usersNode.Id }
        });

        var tenant = await GetRequiredService<Volo.Abp.TenantManagement.ITenantManager>().CreateAsync("filtered-menus");
        var tenantId = tenant.Id;
        await WithUnitOfWorkAsync(() => GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>().InsertAsync(tenant));

        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(() => _menuManager.EnsureTenantMenusAsync(tenantId));
            var fullCount = await _menuRepository.GetCountAsync();

            var preview = await WithUnitOfWorkAsync(() => _menuManager.PreviewResetAsync(tenant, package.Id));
            await WithUnitOfWorkAsync(new AbpUnitOfWorkOptions { IsTransactional = true },
                () => _menuManager.ResetTenantMenusAsync(tenant, package.Id, preview.Stamp));

            var tenantMenus = await _menuRepository.GetListAsync();
            ((long)tenantMenus.Count).ShouldBeLessThan(fullCount);

            tenantMenus.Select(x => x.Path).OrderBy(x => x, StringComparer.Ordinal).ShouldBe([
                "/administration/identity", "/administration/identity/users",
                "/system", "/system/monitoring", "/system/server-monitor"
            ]);
        }
    }

    [Fact]
    public async Task Tenant_Context_Rejected()
    {
        await CleanAsync();
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await Should.ThrowAsync<BusinessException>(async () =>
            {
                await _packageAppService.GetListAsync(new TenantPackageListInput());
            });
        }
    }

    [Fact]
    public async Task Apply_Package_Via_Tenant_Service_Resets_And_Persists_PackageId()
    {
        await CleanAsync();
        var tenantAppService = GetRequiredService<TenantAppService>();
        var tenantRepository = GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>();

        var package = await _packageAppService.CreateAsync(new TenantPackageCreateDto { Name = "应用套餐" });
        List<Menu> template;
        using (_dataFilter.Disable<IMultiTenant>())
        {
            template = await _menuRepository.GetListAsync(x => x.TenantId == null);
        }
        var serverMonitor = template.First(x => x.Path == "/system/server-monitor");
        var usersNode = template.First(x => x.Path == "/administration/identity/users");
        await _packageAppService.UpdateMenuSelectionAsync(package.Id, new UpdateTenantPackageMenusDto
        {
            MenuIds = new List<Guid> { serverMonitor.Id, usersNode.Id }
        });

        var tenantManager = GetRequiredService<Volo.Abp.TenantManagement.ITenantManager>();
        var tenant = await tenantManager.CreateAsync("apply-pkg-test");
        var tenantId = tenant.Id;
        await WithUnitOfWorkAsync(() => tenantRepository.InsertAsync(tenant));

        var emptyPackage = await _packageAppService.CreateAsync(new TenantPackageCreateDto { Name = "空套餐" });
        await Should.ThrowAsync<BusinessException>(async () =>
        {
            await tenantAppService.ApplyPackageAsync(tenantId, new ApplyTenantPackageDto { PackageId = emptyPackage.Id, PreviewStamp = "outdated" });
        });

        await Should.ThrowAsync<BusinessException>(async () =>
        {
            await tenantAppService.ApplyPackageAsync(tenantId, new ApplyTenantPackageDto { PackageId = Guid.NewGuid(), PreviewStamp = "outdated" });
        });

        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(() => _menuManager.EnsureTenantMenusAsync(tenantId));
            await WithUnitOfWorkAsync(new AbpUnitOfWorkOptions { IsTransactional = true }, () => _menuAppService.CreateAsync(new MenuCreateDto
            {
                Type = MenuTypeEnum.Menu,
                Title = "自定义页",
                Path = "/custom-page",
            }));
        }

        var changes = await tenantAppService.PreviewPackageAsync(tenantId, new() { PackageId = package.Id });
        changes.Removed.ShouldContain("自定义页（/custom-page）");
        changes.Removed.ShouldNotContain(item => item.Contains(usersNode.Path!));
        changes.Added.ShouldBeEmpty();
        (await tenantRepository.GetAsync(tenantId)).GetProperty<string>(AbpAdminTenantConsts.PackageIdPropertyName).ShouldBeNull();
        using (_currentTenant.Change(tenantId))
        {
            (await _menuRepository.GetListAsync(menu => menu.Path == "/custom-page")).ShouldHaveSingleItem();
        }
        await Should.ThrowAsync<BusinessException>(() =>
            tenantAppService.PreviewPackageAsync(tenantId, new() { PackageId = emptyPackage.Id }));

        await ApplyAndCheckLogAsync(package.Id, "已重置租户 apply-pkg-test 的菜单，来源为套餐 应用套餐");

        var reloadedTenant = await tenantRepository.GetAsync(tenantId);
        reloadedTenant.GetProperty<string>(AbpAdminTenantConsts.PackageIdPropertyName).ShouldBe(package.Id.ToString());

        using (_currentTenant.Change(tenantId))
        {
            var paths = (await _menuRepository.GetListAsync()).Select(x => x.Path).ToList();
            paths.ShouldNotContain("/custom-page");
            paths.ShouldContain("/system/server-monitor");
            paths.ShouldContain("/administration/identity/users");
            paths.ShouldNotContain("/welcome");
        }

        await ApplyAndCheckLogAsync(null, "已重置租户 apply-pkg-test 的菜单，来源为全量模板");
        (await tenantRepository.GetAsync(tenantId)).ExtraProperties.ShouldNotContainKey(AbpAdminTenantConsts.PackageIdPropertyName);

        async Task ApplyAndCheckLogAsync(Guid? packageId, string expected)
        {
            var preview = await tenantAppService.PreviewPackageAsync(tenantId, new() { PackageId = packageId });
            var input = new ApplyTenantPackageDto { PackageId = packageId, PreviewStamp = preview.PreviewStamp };
            var variables = OperationLogScope.Begin();
            try
            {
                await tenantAppService.ApplyPackageAsync(tenantId, input);
                var template = typeof(TenantAppService).GetMethod(nameof(TenantAppService.ApplyPackageAsync))!
                    .GetCustomAttribute<OperationLogAttribute>()!.Success;
                var args = new Dictionary<string, object?> { ["id"] = tenantId, ["input"] = input };
                var functions = new Dictionary<string, IOperationLogParseFunction>
                {
                    ["tenant"] = GetRequiredService<TenantOperationLogParseFunction>(),
                    ["tenantPackage"] = GetRequiredService<TenantPackageOperationLogParseFunction>()
                };
                (await OperationLogTemplates.RenderAsync(template, args, functions)).ShouldBe(expected);
            }
            finally
            {
                variables.Clear();
            }
        }
    }

    [Fact]
    public async Task Lazy_Copy_Converges_To_Package_Without_Explicit_Apply()
    {
        await CleanAsync();
        var tenantRepository = GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>();
        var packageRepository = GetRequiredService<IRepository<TenantPackage, Guid>>();

        var package = new TenantPackage(Guid.NewGuid(), "懒拷贝套餐");
        List<Menu> template;
        using (_dataFilter.Disable<IMultiTenant>())
        {
            template = await _menuRepository.GetListAsync(x => x.TenantId == null);
        }
        var serverMonitor = template.First(x => x.Path == "/system/server-monitor");
        package.SetMenus(new[] { serverMonitor.Id }, GetRequiredService<Volo.Abp.Guids.IGuidGenerator>());
        await WithUnitOfWorkAsync(() => packageRepository.InsertAsync(package, autoSave: true));

        var tenantManager2 = GetRequiredService<Volo.Abp.TenantManagement.ITenantManager>();
        var tenant2 = await tenantManager2.CreateAsync("lazy-pkg-test");
        var tenantId = tenant2.Id;
        tenant2.SetProperty(AbpAdminTenantConsts.PackageIdPropertyName, package.Id.ToString());
        await WithUnitOfWorkAsync(() => tenantRepository.InsertAsync(tenant2));

        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(() => _menuManager.EnsureTenantMenusAsync(tenantId));
            var paths = (await _menuRepository.GetListAsync()).Select(x => x.Path).ToList();
            paths.ShouldContain("/system/server-monitor");
            paths.ShouldNotContain("/welcome");
        }
    }
}
