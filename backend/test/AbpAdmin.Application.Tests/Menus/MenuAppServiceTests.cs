using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using AbpAdmin.Tenants;
using MenuKeys = AbpAdmin.Permissions.AbpAdminPermissions.Menus;
using Xunit;

namespace AbpAdmin.Menus;

public abstract class MenuAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IMenuAppService _menuAppService;
    private readonly IMyMenuAppService _myMenuAppService;
    private readonly IRepository<Menu, Guid> _menuRepository;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IDataFilter _dataFilter;
    private readonly ICurrentTenant _currentTenant;
    private readonly MenuManager _menuManager;

    protected MenuAppServiceTests()
    {
        _menuAppService = GetRequiredService<IMenuAppService>();
        _myMenuAppService = GetRequiredService<IMyMenuAppService>();
        _menuRepository = GetRequiredService<IRepository<Menu, Guid>>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
        _dataFilter = GetRequiredService<IDataFilter>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _menuManager = GetRequiredService<MenuManager>();
    }

    private async Task<Guid> CreateMenuTenantAsync()
    {
        var tenant = await GetRequiredService<Volo.Abp.TenantManagement.ITenantManager>()
            .CreateAsync($"menu-{Guid.NewGuid():N}"[..30]);
        await WithUnitOfWorkAsync(() => GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>().InsertAsync(tenant));
        return tenant.Id;
    }

    private async Task CleanMenusAsync()
    {
        using (_dataFilter.Disable<IMultiTenant>())
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _menuRepository.DeleteAsync(_ => true);
            });
        }
    }

    private async Task<Menu> CreateMenuAsync(string title, string? path = null, int orderNo = 100)
    {
        var menu = new Menu(_guidGenerator.Create(), null, null,
            path == null ? MenuTypeEnum.Catalog : MenuTypeEnum.Menu,
            title, name: null, path: path, orderNo: orderNo);
        await WithUnitOfWorkAsync(() => _menuRepository.InsertAsync(menu, autoSave: true));
        return menu;
    }

    [Fact]
    public async Task Seed_Should_Be_Idempotent()
    {
        await CleanMenusAsync();

        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());

        using (_dataFilter.Disable<IMultiTenant>())
        {
            var count = await _menuRepository.GetCountAsync();
            count.ShouldBe(MenuTemplateDefinition.All.Count);
        }
    }

    [Fact]
    public async Task Upgrade_Should_Move_Old_Defaults_And_Preserve_Ids_And_Customizations()
    {
        await CleanMenusAsync();
        var platform = LegacyMenu(null, MenuTypeEnum.Catalog, "平台管理", "administration", "/administration", 800);
        var config = LegacyMenu(null, MenuTypeEnum.Catalog, "设置中心", "configuration", "/configuration", 1000);
        var baseSettings = LegacyMenu(config.Id, MenuTypeEnum.Catalog, "平台设置", "base-settings", "/administration/base-settings", 1040);
        var settings = LegacyMenu(baseSettings.Id, MenuTypeEnum.Menu, "通用设置", "settings", "/administration/settings", 141, "SettingUi.ShowSettingPage");
        var menus = LegacyMenu(baseSettings.Id, MenuTypeEnum.Menu, "自定义菜单标题", "menus", "/administration/menus", 1234, "AbpAdmin.Menus");
        var financeConfig = LegacyMenu(config.Id, MenuTypeEnum.Catalog, "会计设置", "finance-config", "/finance/configuration", 1030);
        var rules = LegacyMenu(financeConfig.Id, MenuTypeEnum.Menu, "自动记账规则", "finance-rules", "/finance/rules", 662, "Finance.Rule.View");
        financeConfig.Disable();
        await WithUnitOfWorkAsync(() => _menuRepository.InsertManyAsync([platform, config, baseSettings, settings, menus, financeConfig, rules]));

        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());

        await WithUnitOfWorkAsync(async () =>
        {
            var byPath = (await _menuRepository.GetListAsync()).ToDictionary(x => x.Path!);
            byPath[config.Path!].IsHide.ShouldBeTrue();
            byPath[settings.Path!].Id.ShouldBe(settings.Id);
            byPath[settings.Path!].Title.ShouldBe("扩展配置");
            byPath[settings.Path!].ParentId.ShouldBe(platform.Id);
            byPath[settings.Path!].PermissionName.ShouldBe("SettingUi.ShowSettingPage");
            byPath[settings.Path!].GetTemplateKey().ShouldBe("settings");
            byPath[menus.Path!].Id.ShouldBe(menus.Id);
            byPath[menus.Path!].Title.ShouldBe("自定义菜单标题");
            byPath[menus.Path!].OrderNo.ShouldBe(1234);
            byPath[rules.Path!].ParentId.ShouldBe(financeConfig.Id);
            byPath[financeConfig.Path!].IsEnabled.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Tenant_Upgrade_Should_Retain_Only_The_Previously_Selected_Settings_Leaf()
    {
        await CleanMenusAsync();
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var config = LegacyMenu(null, MenuTypeEnum.Catalog, "设置中心", "configuration", "/configuration", 1000);
            var baseSettings = LegacyMenu(config.Id, MenuTypeEnum.Catalog, "平台设置", "base-settings", "/administration/base-settings", 1040);
            var settings = LegacyMenu(baseSettings.Id, MenuTypeEnum.Menu, "通用设置", "settings", "/administration/settings", 141, "SettingUi.ShowSettingPage");
            await WithUnitOfWorkAsync(() => _menuRepository.InsertManyAsync([config, baseSettings, settings]));

            await WithUnitOfWorkAsync(() => _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value));
            await WithUnitOfWorkAsync(() => _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value));

            await WithUnitOfWorkAsync(async () =>
            {
                var byPath = (await _menuRepository.GetListAsync()).ToDictionary(x => x.Path!);
                byPath.Values.Where(x => x.Type == MenuTypeEnum.Menu).Select(x => x.Id).ShouldBe([settings.Id]);
                byPath[settings.Path!].ParentId.ShouldBe(byPath["/administration"].Id);
                byPath[settings.Path!].IsHide.ShouldBeFalse();
                byPath[settings.Path!].PermissionName.ShouldBe("SettingUi.ShowSettingPage");
            });
        }
    }

    private Menu LegacyMenu(Guid? parentId, MenuTypeEnum type, string title, string name, string path,
        int order, string? permission = null) => new(_guidGenerator.Create(), _currentTenant.Id, parentId,
        type, title, name, path, orderNo: order, permissionName: permission);

    [Fact]
    public async Task Fresh_Template_Groups_Operations_Employees_And_Tenants_Without_Duplicating_Pages()
    {
        await CleanMenusAsync();
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        var visible = await WithUnitOfWorkAsync(() => _myMenuAppService.GetAsync());
        visible.Items.Select(x => x.Title).ShouldBe(["工作台", "员工与权限", "租户管理", "平台管理", "业务中心", "资金与财务", "系统运维"]);
        var paths = Flatten(visible.Items).Select(x => x.Path).ToList();
        paths.Distinct().Count().ShouldBe(paths.Count);
        paths.ShouldNotContain("/order-payments");
        paths.ShouldNotContain("/system/data-dictionary");
        paths.ShouldNotContain("/administration/settings");
        paths.ShouldNotContain("/finance/settings");
        paths.ShouldNotContain("/finance/accounts");
        paths.ShouldNotContain("/finance/rules");
        paths.ShouldNotContain("/finance/period");
        visible.Items.Single(x => x.Path == "/business").Children.Select(x => x.Path)
            .ShouldBe(["/administration/members", "/collection/orders", "/operations/payments"]);
        visible.Items.Single(x => x.Path == "/administration/identity").Children.Select(x => x.Title)
            .ShouldBe(["员工账号", "部门", "角色", "后台菜单管理", "登录与安全", "用户身份属性"]);
        visible.Items.Single(x => x.Path == "/administration/saas").Children.Select(x => x.Title)
            .ShouldBe(["租户", "租户功能版本", "租户菜单套餐"]);
        visible.Items.Single(x => x.Path == "/administration").Children.Select(x => x.Title)
            .ShouldBe(["模块管理", "平台功能与额度", "应用接入", "语言与区域", "通知与模板", "文件管理"]);
        Flatten(visible.Items).Single(x => x.Path == "/system/background-jobs").Title.ShouldBe("后台队列");
        visible.Items.Single(x => x.Path == "/financial-management").Children.Select(x => x.Path)
            .ShouldBe(["/user-funds", "/web3/operations", "/finance"]);
        visible.Items.Single(x => x.Path == "/financial-management").Children.Select(x => x.Title)
            .ShouldBe(["用户资金", "钱包与链网", "会计与对账"]);
        Flatten(visible.Items).Single(x => x.Path == "/user-funds").Children.Select(x => x.Path)
            .ShouldBe(["/collection/member-funds", "/collection/withdrawals", "/finance/balance-adjustments"]);
        Flatten(visible.Items).Single(x => x.Path == "/collection/member-funds").Title.ShouldBe("用户余额");
        Flatten(visible.Items).Single(x => x.Path == "/finance/balances").Title.ShouldBe("账簿余额");
    }

    [Fact]
    public async Task V4_Upgrade_Renames_Member_Funds_And_Puts_Withdrawals_Before_Adjustments()
    {
        await CleanMenusAsync();
        var original = await InsertPublishedLayoutAsync(4);
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());

        var visible = await WithUnitOfWorkAsync(() => _myMenuAppService.GetAsync());
        var funds = Flatten(visible.Items).Single(x => x.Path == "/user-funds");
        funds.Children.Select(x => x.Path).ShouldBe([
            "/collection/member-funds", "/collection/withdrawals", "/finance/balance-adjustments"
        ]);
        funds.Children.Select(x => x.Title).ShouldBe(["用户余额", "提现审核与打款", "余额调整审批"]);
        await WithUnitOfWorkAsync(async () =>
        {
            (await _menuRepository.GetAsync(original["collection-member-funds"].Id)).Id
                .ShouldBe(original["collection-member-funds"].Id);
            (await _menuRepository.GetAsync(original["collection-withdrawals"].Id)).OrderNo.ShouldBe(612);
            (await _menuRepository.GetAsync(original["finance-balance-adjustments"].Id)).OrderNo.ShouldBe(613);
        });
    }

    [Fact]
    public async Task V4_Upgrade_Preserves_Custom_Member_Funds_Title_And_Sibling_Order()
    {
        await CleanMenusAsync();
        var original = await InsertPublishedLayoutAsync(4);
        await WithUnitOfWorkAsync(async () =>
        {
            var funds = await _menuRepository.GetAsync(original["collection-member-funds"].Id);
            funds.SetTitle("项目余额");
            var withdrawal = await _menuRepository.GetAsync(original["collection-withdrawals"].Id);
            withdrawal.SetOrderNo(42);
            var adjustment = await _menuRepository.GetAsync(original["finance-balance-adjustments"].Id);
            adjustment.SetOrderNo(7);
        });
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        await WithUnitOfWorkAsync(async () =>
        {
            (await _menuRepository.GetAsync(original["collection-member-funds"].Id)).Title.ShouldBe("项目余额");
            (await _menuRepository.GetAsync(original["collection-withdrawals"].Id)).OrderNo.ShouldBe(42);
            (await _menuRepository.GetAsync(original["finance-balance-adjustments"].Id)).OrderNo.ShouldBe(7);
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public async Task Published_Layouts_Upgrade_Without_Replacing_Ids_Paths_Or_Package_References(int version)
    {
        await CleanMenusAsync();
        var original = await InsertPublishedLayoutAsync(version);
        var package = new TenantPackage(_guidGenerator.Create(), "版本升级配置套餐");
        package.SetMenus([original["finance-rules"].Id], _guidGenerator);
        var packages = GetRequiredService<IRepository<TenantPackage, Guid>>();
        await WithUnitOfWorkAsync(() => packages.InsertAsync(package));

        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());

        await WithUnitOfWorkAsync(async () =>
        {
            var current = (await _menuRepository.GetListAsync()).ToDictionary(x => x.GetTemplateKey()!);
            foreach (var (key, old) in original)
            {
                current[key].Id.ShouldBe(old.Id);
                current[key].Path.ShouldBe(old.Path);
                current[key].GetTemplateVersion().ShouldBe(9);
            }
            current["identity"].Title.ShouldBe("员工与权限");
            current["identity-users"].Title.ShouldBe("员工账号");
            current["members"].PermissionName.ShouldBe("AbpAdmin.Members");
            current["identity"].ParentId.ShouldBeNull();
            current["saas"].ParentId.ShouldBeNull();
            current["features"].ParentId.ShouldBe(current["administration"].Id);
            current["features"].IsHostOnlyTemplate().ShouldBeTrue();
            current["features"].Title.ShouldBe("平台功能与额度");
            current["data-dictionary"].IsHide.ShouldBeTrue();
            current["menus"].ParentId.ShouldBe(current["identity"].Id);
            current["openiddict"].ParentId.ShouldBe(current["identity"].Id);
            current["members"].ParentId.ShouldBe(current["business"].Id);
            current["collection-orders"].ParentId.ShouldBe(current["business"].Id);
            current["operations-payments"].ParentId.ShouldBe(current["business"].Id);
            current["web3-operations"].ParentId.ShouldBe(current["financial-management"].Id);
            current["collection-withdrawals"].ParentId.ShouldBe(current["user-funds"].Id);
            current["collection-withdrawals"].IsHide.ShouldBeFalse();
            current["collection-withdrawals"].IsHostOnlyTemplate().ShouldBeTrue();
            current["collection-withdrawals"].PermissionName.ShouldBeNull();
            current["collection-withdrawals"].GetAnyPermissionNames().ShouldBe(
                ["AbpAdmin.Collection.WithdrawAdmin", "AbpAdmin.Collection.Network.Admin", "SettingUi.ShowSettingPage"]);
            current["operations-payments"].GetAnyPermissionNames().ShouldContain("AbpAdmin.Collection.Collections");
            current["business"].IsHide.ShouldBeFalse();
            current["order-payments"].ParentId.ShouldBe(current["business"].Id);
            current["order-payments"].IsHide.ShouldBeTrue();
            current["financial-management"].Title.ShouldBe("资金与财务");
            current["administration"].OrderNo.ShouldBe(40);
            current["system"].OrderNo.ShouldBe(400);
            current["finance-overview"].PermissionName.ShouldBeNull();
            current["finance-overview"].GetAnyPermissionNames().ShouldContain("Finance.Rule.View");
            current["finance-rules"].IsHide.ShouldBeTrue();
            (await packages.WithDetailsAsync(x => x.Menus)).Single(x => x.Id == package.Id).Menus.Single().TemplateMenuId
                .ShouldBe(original["finance-rules"].Id);
        });
    }

    [Fact]
    public async Task V1_Upgrade_Preserves_Custom_Fields_And_Keeps_Custom_Trading_Descendants_In_Business()
    {
        await CleanMenusAsync();
        var original = await InsertPublishedLayoutAsync(1);
        var customChild = LegacyMenu(original["order-payments"].Id, MenuTypeEnum.Menu,
            "项目自己的业务", "custom-work", "/custom-work", 123);
        await WithUnitOfWorkAsync(async () =>
        {
            var finance = await _menuRepository.GetAsync(original["financial-management"].Id);
            finance.SetTitle("项目资金台");
            finance.SetIcon("customIcon");
            finance.SetOrderNo(2345);
            await _menuRepository.UpdateAsync(finance);
            await _menuRepository.InsertAsync(customChild);
        });

        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        var visible = await WithUnitOfWorkAsync(() => _myMenuAppService.GetAsync());
        visible.Items.ShouldNotContain(x => x.Path == "/order-payments" || x.Path == customChild.Path);
        var business = visible.Items.Single(x => x.Path == "/business");
        business.Children.Single(x => x.Path == "/order-payments").Children.ShouldContain(x => x.Path == customChild.Path);
        await WithUnitOfWorkAsync(async () =>
        {
            var finance = await _menuRepository.GetAsync(original["financial-management"].Id);
            finance.Title.ShouldBe("项目资金台");
            finance.Icon.ShouldBe("customIcon");
            finance.OrderNo.ShouldBe(2345);
            (await _menuRepository.GetAsync(customChild.Id)).ParentId.ShouldBe(original["order-payments"].Id);
        });
    }

    [Fact]
    public async Task V1_Upgrade_Does_Not_Reenable_Children_From_Disabled_Trading_Ancestor_Or_Move_Custom_Parents()
    {
        await CleanMenusAsync();
        var original = await InsertPublishedLayoutAsync(1);
        var customParent = LegacyMenu(null, MenuTypeEnum.Catalog, "自定义分组", "custom-group", "/custom-group", 150);
        await WithUnitOfWorkAsync(async () =>
        {
            await _menuRepository.InsertAsync(customParent);
            var trading = await _menuRepository.GetAsync(original["order-payments"].Id);
            trading.Disable();
            await _menuRepository.UpdateAsync(trading);
            var payments = await _menuRepository.GetAsync(original["operations-payments"].Id);
            payments.SetParent(customParent.Id);
            await _menuRepository.UpdateAsync(payments);
        });
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        await WithUnitOfWorkAsync(async () =>
        {
            (await _menuRepository.GetAsync(original["collection-orders"].Id)).ParentId.ShouldBe(original["order-payments"].Id);
            (await _menuRepository.GetAsync(original["web3-operations"].Id)).ParentId.ShouldBe(original["order-payments"].Id);
            (await _menuRepository.GetAsync(original["operations-payments"].Id)).ParentId.ShouldBe(customParent.Id);
        });
        var visible = await WithUnitOfWorkAsync(() => _myMenuAppService.GetAsync());
        Flatten(visible.Items).ShouldNotContain(x => x.Path == "/collection/orders" || x.Path == "/web3/operations");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Legacy_Custom_Settings_Stay_In_Platform_While_Independent_Custom_Roots_Are_Preserved(int version)
    {
        await CleanMenusAsync();
        var original = await InsertPublishedLayoutAsync(version);
        var customSettings = LegacyMenu(original["configuration"].Id, MenuTypeEnum.Menu,
            "第三方模块参数", "custom-settings", "/custom-settings", 1500);
        var independent = LegacyMenu(null, MenuTypeEnum.Menu, "独立工作区", "independent", "/independent", 2000);
        await WithUnitOfWorkAsync(() => _menuRepository.InsertManyAsync([customSettings, independent]));
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        var visible = await WithUnitOfWorkAsync(() => _myMenuAppService.GetAsync());
        visible.Items.ShouldNotContain(x => x.Path == "/configuration" || x.Path == customSettings.Path);
        Flatten(visible.Items.Single(x => x.Path == "/administration").Children)
            .ShouldContain(x => x.Path == customSettings.Path);
        visible.Items.ShouldContain(x => x.Path == independent.Path);
        await WithUnitOfWorkAsync(async () =>
        {
            var compatibilityRoot = await _menuRepository.GetAsync(original["configuration"].Id);
            compatibilityRoot.ParentId.ShouldBe(original["administration"].Id);
            compatibilityRoot.IsHide.ShouldBe(version == 1);
            (await _menuRepository.GetAsync(customSettings.Id)).ParentId.ShouldBe(compatibilityRoot.Id);
            (await _menuRepository.GetAsync(independent.Id)).ParentId.ShouldBeNull();
        });
    }

    [Fact]
    public async Task Explicit_Configuration_Package_Keeps_Only_The_Selected_Compatibility_Page()
    {
        await CleanMenusAsync();
        var original = await InsertPublishedLayoutAsync(1);
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await WithUnitOfWorkAsync(() => _menuManager.EnsureTenantMenusAsync(_currentTenant.Id!.Value,
                [original["finance-rules"].Id]));
            await WithUnitOfWorkAsync(async () =>
            {
                var menus = await _menuRepository.GetListAsync();
                var leaf = menus.Single(x => x.Type == MenuTypeEnum.Menu);
                leaf.Path.ShouldBe("/finance/rules");
                leaf.PermissionName.ShouldBe("Finance.Rule.View");
                leaf.IsHide.ShouldBeFalse();
                menus.ShouldNotContain(x => x.Path == "/finance/overview" || x.Path == "/finance/vouchers");
            });
        }
    }

    [Fact]
    public async Task V1_Tenant_Config_Snapshot_Keeps_Selected_Leaves_And_Their_Permissions()
    {
        await CleanMenusAsync();
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var original = await InsertPublishedLayoutAsync(1, ["financial-management", "finance", "finance-rules"]);
            await WithUnitOfWorkAsync(() => _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value));
            await WithUnitOfWorkAsync(() => _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value));
            await WithUnitOfWorkAsync(async () =>
            {
                var menus = await _menuRepository.GetListAsync();
                menus.Count.ShouldBe(3);
                var rules = menus.Single(x => x.Type == MenuTypeEnum.Menu);
                rules.Id.ShouldBe(original["finance-rules"].Id);
                rules.IsHide.ShouldBeFalse();
                rules.PermissionName.ShouldBe("Finance.Rule.View");
                menus.Single(x => x.GetTemplateKey() == "financial-management").Title.ShouldBe("资金与财务");
            });
        }
    }

    [Fact]
    public async Task V3_Upgrade_Preserves_Custom_Workspace_And_Withdrawal_Fields()
    {
        await CleanMenusAsync();
        var original = await InsertPublishedLayoutAsync(3);
        var customParent = await CreateMenuAsync("自定义资金目录");
        await WithUnitOfWorkAsync(async () =>
        {
            var payment = await _menuRepository.GetAsync(original["operations-payments"].Id);
            payment.SetTitle("我的收款");
            payment.SetAnyPermissionNames(["Custom.Payments"]);
            var withdrawal = await _menuRepository.GetAsync(original["collection-withdrawals"].Id);
            withdrawal.SetParent(customParent.Id);
            withdrawal.SetTitle("我的提现");
            withdrawal.SetOrderNo(9876);
            withdrawal.SetPermissionName("Custom.Withdrawals");
        });
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        await WithUnitOfWorkAsync(async () =>
        {
            var payment = await _menuRepository.GetAsync(original["operations-payments"].Id);
            payment.Title.ShouldBe("我的收款");
            payment.GetAnyPermissionNames().ShouldBe(["Custom.Payments"]);
            var withdrawal = await _menuRepository.GetAsync(original["collection-withdrawals"].Id);
            withdrawal.ParentId.ShouldBe(customParent.Id);
            withdrawal.Title.ShouldBe("我的提现");
            withdrawal.OrderNo.ShouldBe(9876);
            withdrawal.PermissionName.ShouldBe("Custom.Withdrawals");
        });
    }

    [Fact]
    public async Task V6_Tenant_With_Only_Members_Gains_The_Business_Folder_And_No_Employee_Access()
    {
        await CleanMenusAsync();
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var original = await InsertPublishedLayoutAsync(6, ["administration", "members"]);
            await WithUnitOfWorkAsync(() => _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value));
            await WithUnitOfWorkAsync(() => _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value));
            await WithUnitOfWorkAsync(async () =>
            {
                var menus = await _menuRepository.GetListAsync();
                var member = menus.Single(x => x.Type == MenuTypeEnum.Menu);
                member.Id.ShouldBe(original["members"].Id);
                member.ParentId.ShouldBe(menus.Single(x => x.GetTemplateKey() == "business").Id);
                member.PermissionName.ShouldBe("AbpAdmin.Members");
                menus.ShouldNotContain(x => x.GetTemplateKey() == "identity");
            });
            var visible = await WithUnitOfWorkAsync(() => _myMenuAppService.GetAsync());
            Flatten(visible.Items).Select(x => x.Path).ShouldBe(["/business", "/administration/members"]);
        }
    }

    [Fact]
    public async Task V3_Tenant_Upgrade_Does_Not_Add_Host_Leaves_Or_Expand_Selected_Permissions()
    {
        await CleanMenusAsync();
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var original = await InsertPublishedLayoutAsync(3, ["financial-management", "operations-payments"]);
            await WithUnitOfWorkAsync(() => _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value));
            await WithUnitOfWorkAsync(async () =>
            {
                var stored = await _menuRepository.GetListAsync();
                stored.Where(x => x.GetTemplateKey() != "business").Select(x => x.Id).OrderBy(x => x)
                    .ShouldBe(original.Values.Select(x => x.Id).OrderBy(x => x));
                stored.Single(x => x.GetTemplateKey() == "operations-payments").ParentId
                    .ShouldBe(stored.Single(x => x.GetTemplateKey() == "business").Id);
                stored.Single(x => x.GetTemplateKey() == "operations-payments").GetAnyPermissionNames()
                    .ShouldBe(["AbpAdmin.Collection.Payments.View", "SettingUi.ShowSettingPage"]);
            });
            var visible = await WithUnitOfWorkAsync(() => _myMenuAppService.GetAsync());
            Flatten(visible.Items).ShouldNotContain(x => x.Path == "/operations/payments" || x.Path == "/collection/withdrawals");
        }
    }

    private async Task<Dictionary<string, Menu>> InsertPublishedLayoutAsync(int version, string[]? selectedKeys = null)
    {
        var definitions = (version switch
            {
                0 => MenuTemplateDefinition.PreviousLayout,
                1 => MenuTemplateDefinition.Version1Layout,
                2 => MenuTemplateDefinition.Version2Layout,
                3 => MenuTemplateDefinition.Version3Layout,
                4 => MenuTemplateDefinition.Version4Layout,
                5 => MenuTemplateDefinition.Version5Layout,
                6 => MenuTemplateDefinition.Version6Layout,
                7 => MenuTemplateDefinition.Version7Layout,
                8 => MenuTemplateDefinition.Version8Layout,
                _ => throw new ArgumentOutOfRangeException(nameof(version))
            })
            .Where(x => x.Key != "biz-template-data-scope" && (selectedKeys == null || selectedKeys.Contains(x.Key))).ToArray();
        var ids = definitions.ToDictionary(x => x.Key, _ => _guidGenerator.Create());
        var menus = definitions.ToDictionary(x => x.Key, x =>
        {
            var menu = new Menu(ids[x.Key], _currentTenant.Id, x.ParentKey == null ? null : ids[x.ParentKey],
                x.Type, x.Title, x.Name, x.Path, x.Icon, x.OrderNo, x.IsHide, true, x.PermissionName);
            menu.SetAnyPermissionNames(x.AnyPermissionNames ?? []);
            if (version > 0) menu.SetTemplate(x.Key, version, x.HostOnly);
            return menu;
        });
        await WithUnitOfWorkAsync(() => _menuRepository.InsertManyAsync(menus.Values));
        return menus;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task V8_Hides_Default_Dictionary_But_Preserves_The_Entry_And_Subsequent_Visibility_Choice(bool tenant)
    {
        await CleanMenusAsync();
        using var scope = _currentTenant.Change(tenant ? Guid.NewGuid() : null);
        var original = await InsertPublishedLayoutAsync(7, ["administration", "files", "data-dictionary"]);
        var dictionary = original["data-dictionary"];
        dictionary.IsHide.ShouldBeFalse();
        Task UpgradeAsync() => tenant
            ? _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value)
            : _menuManager.SeedHostTemplateAsync();
        await WithUnitOfWorkAsync(UpgradeAsync);
        await WithUnitOfWorkAsync(async () =>
        {
            var entry = await _menuRepository.GetAsync(dictionary.Id);
            entry.Path.ShouldBe("/system/data-dictionary");
            entry.PermissionName.ShouldBe(dictionary.PermissionName);
            entry.IsHide.ShouldBeTrue();
            (await _menuRepository.GetAsync(original["files"].Id)).IsHide.ShouldBeFalse();
            entry.SetVisible(true);
            await _menuRepository.UpdateAsync(entry);
        });
        await WithUnitOfWorkAsync(UpgradeAsync);
        await WithUnitOfWorkAsync(async () =>
            (await _menuRepository.GetAsync(dictionary.Id)).IsHide.ShouldBeFalse());
    }

    [Fact]
    public async Task V2_Tenant_Workspace_Upgrade_Fixes_Default_Subview_Permissions_Without_Adding_Leaves()
    {
        await CleanMenusAsync();
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var original = await InsertPublishedLayoutAsync(2,
                ["financial-management", "finance", "finance-vouchers", "administration", "configuration-integrations", "webhooks"]);
            await WithUnitOfWorkAsync(() => _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value));
            await WithUnitOfWorkAsync(() => _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value));

            await WithUnitOfWorkAsync(async () =>
            {
                var current = (await _menuRepository.GetListAsync()).ToDictionary(x => x.GetTemplateKey()!);
                current.Keys.Order().ShouldBe(original.Keys.Order());
                foreach (var key in new[] { "finance-vouchers", "webhooks" })
                {
                    var expected = MenuTemplateDefinition.All.Single(x => x.Key == key);
                    current[key].Id.ShouldBe(original[key].Id);
                    current[key].PermissionName.ShouldBeNull();
                    current[key].GetAnyPermissionNames().ShouldBe(expected.AnyPermissionNames!);
                    current[key].GetTemplateVersion().ShouldBe(9);
                }
            });
            var service = MenuServiceWithPermissions(new HashSet<string> { "Finance.Adjust.Approve", "AbpAdmin.Webhooks.SendRecords" });
            var visible = await WithUnitOfWorkAsync(() => service.GetAsync());
            Flatten(visible.Items).Where(x => x.Children.Count == 0).Select(x => x.Path)
                .ShouldBe(["/administration/webhooks", "/finance/vouchers"]);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task V2_Workspace_Upgrade_Preserves_Either_Custom_Permission_Field(bool tenant, bool customAnyPermissions)
    {
        await CleanMenusAsync();
        using (_currentTenant.Change(tenant ? Guid.NewGuid() : null))
        {
            var original = await InsertPublishedLayoutAsync(2,
                ["financial-management", "finance", "finance-vouchers", "administration", "configuration-integrations", "webhooks"]);
            await WithUnitOfWorkAsync(async () =>
            {
                foreach (var key in new[] { "finance-vouchers", "webhooks" })
                {
                    var menu = await _menuRepository.GetAsync(original[key].Id);
                    if (customAnyPermissions) menu.SetAnyPermissionNames(["Project.RestrictedWorkspace"]);
                    else menu.SetPermissionName("Project.RestrictedWorkspace");
                    await _menuRepository.UpdateAsync(menu);
                }
            });
            await WithUnitOfWorkAsync(() => tenant
                ? _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value)
                : _menuManager.SeedHostTemplateAsync());

            await WithUnitOfWorkAsync(async () =>
            {
                foreach (var key in new[] { "finance-vouchers", "webhooks" })
                {
                    var menu = await _menuRepository.GetAsync(original[key].Id);
                    var baseline = MenuTemplateDefinition.Version2Layout.Single(x => x.Key == key);
                    menu.PermissionName.ShouldBe(customAnyPermissions ? baseline.PermissionName : "Project.RestrictedWorkspace");
                    menu.GetAnyPermissionNames().ShouldBe(customAnyPermissions ? ["Project.RestrictedWorkspace"] : []);
                    menu.GetTemplateVersion().ShouldBe(9);
                }
            });
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reconcile_Requires_All_Scope_When_Agent_Scope_Is_Granted(bool allScope)
    {
        await CleanMenusAsync();
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        var permissions = new HashSet<string> { "Finance.Ledger.View", "Finance.Scope.Agent" };
        if (allScope) permissions.Add("Finance.Scope.All");
        var service = MenuServiceWithPermissions(permissions);
        var result = await WithUnitOfWorkAsync(() => service.GetAsync());
        Flatten(result.Items).Any(x => x.Path == "/finance/reconcile").ShouldBe(allScope);
        Flatten(result.Items).ShouldContain(x => x.Path == "/finance/overview");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Tenant_Old_Overview_Uses_Its_Original_Ledger_Permission_And_Never_SettingsRead_Alone(bool ledgerPermission)
    {
        await CleanMenusAsync();
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await InsertPublishedLayoutAsync(1, ["financial-management", "finance", "finance-overview"]);
            await WithUnitOfWorkAsync(() => _menuManager.UpgradeTenantTemplateAsync(_currentTenant.Id!.Value));
            var permissions = new HashSet<string> { "SettingUi.ShowSettingPage" };
            if (ledgerPermission) permissions.Add("Finance.Ledger.View");
            var service = MenuServiceWithPermissions(permissions);
            var result = await WithUnitOfWorkAsync(() => service.GetAsync());
            Flatten(result.Items).Any(x => x.Path == "/finance/overview").ShouldBe(ledgerPermission);
            await WithUnitOfWorkAsync(async () =>
            {
                var overview = (await _menuRepository.GetListAsync()).Single(x => x.Path == "/finance/overview");
                overview.PermissionName.ShouldBe("Finance.Ledger.View");
                overview.GetAnyPermissionNames().ShouldBeEmpty();
            });
        }
    }

    private MyMenuAppService MenuServiceWithPermissions(ISet<string> grantedPermissions)
    {
        var checker = Substitute.For<IPermissionChecker>();
        checker.IsGrantedAsync(Arg.Any<string[]>()).Returns(call =>
        {
            var result = new MultiplePermissionGrantResult();
            foreach (var name in call.Arg<string[]>())
                result.Result[name] = grantedPermissions.Contains(name) ? PermissionGrantResult.Granted : PermissionGrantResult.Prohibited;
            return Task.FromResult(result);
        });
        return new MyMenuAppService(_menuManager, checker)
        {
            LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
        };
    }

    [Theory]
    [InlineData("finance-overview", "/finance/overview/")]
    [InlineData("finance-overview", "/finance/overview?settings=posting")]
    [InlineData("finance-overview", "/finance/overview#summary")]
    [InlineData("finance-reconcile", "/finance/reconcile/")]
    [InlineData("finance-reconcile", "/finance/reconcile?tab=overview")]
    [InlineData("finance-reconcile", "/finance/reconcile#summary")]
    public async Task BuiltIn_Finance_Constraints_Still_Apply_To_Equivalent_Deep_Links(string key, string path)
    {
        await CleanMenusAsync();
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var original = await InsertPublishedLayoutAsync(2, ["financial-management", "finance", key]);
            await WithUnitOfWorkAsync(async () =>
            {
                var menu = await _menuRepository.GetAsync(original[key].Id);
                menu.SetPath(path);
                await _menuRepository.UpdateAsync(menu);
            });
            var permissions = key == "finance-overview"
                ? new HashSet<string> { "SettingUi.ShowSettingPage" }
                : new HashSet<string> { "Finance.Ledger.View", "Finance.Scope.Agent" };
            var visible = await WithUnitOfWorkAsync(() => MenuServiceWithPermissions(permissions).GetAsync());
            Flatten(visible.Items).ShouldNotContain(x => x.Path == path);
        }
    }

    [Theory]
    [InlineData("finance-overview")]
    [InlineData("finance-reconcile")]
    public async Task Repurposed_Finance_Template_Node_Uses_Its_Custom_Route_And_Permission(string key)
    {
        await CleanMenusAsync();
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var original = await InsertPublishedLayoutAsync(2, ["financial-management", "finance", key]);
            await WithUnitOfWorkAsync(new AbpUnitOfWorkOptions { IsTransactional = true }, () => _menuAppService.UpdateAsync(original[key].Id, new MenuUpdateDto
            {
                Type = MenuTypeEnum.Menu,
                Title = "我的配置入口",
                ParentId = original["finance"].Id,
                Path = "/administration/identity/security-logs?settings=policy",
                PermissionName = "SettingUi.ShowSettingPage",
                IsEnabled = true
            }));
            var permissions = new HashSet<string> { "SettingUi.ShowSettingPage", "Finance.Scope.Agent" };
            var visible = await WithUnitOfWorkAsync(() => MenuServiceWithPermissions(permissions).GetAsync());
            Flatten(visible.Items).ShouldContain(x => x.Path == "/administration/identity/security-logs?settings=policy");
            var denied = await WithUnitOfWorkAsync(() => MenuServiceWithPermissions(new HashSet<string>()).GetAsync());
            Flatten(denied.Items).ShouldNotContain(x => x.Path == "/administration/identity/security-logs?settings=policy");
        }
    }

    [Theory]
    [InlineData("AbpAdmin.ModuleManagement")]
    [InlineData("AbpAdmin.ModuleManagement.Update")]
    public async Task Tenant_Module_Only_Role_Never_Receives_Host_Module_Management(string permission)
    {
        await CleanMenusAsync();
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        using (_currentTenant.Change(await CreateMenuTenantAsync()))
        {
            var visible = await WithUnitOfWorkAsync(() => MenuServiceWithPermissions(new HashSet<string> { permission }).GetAsync());
            Flatten(visible.Items).Select(x => x.Path).ShouldBe(["/welcome"]);
        }
    }

    [Fact]
    public async Task Tenant_Settings_Only_Role_Receives_Only_Its_Usable_Configuration_Workspaces()
    {
        await CleanMenusAsync();
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        using (_currentTenant.Change(await CreateMenuTenantAsync()))
        {
            var visible = await WithUnitOfWorkAsync(() => MenuServiceWithPermissions(
                new HashSet<string> { "SettingUi.ShowSettingPage" }).GetAsync());
            Flatten(visible.Items).Where(x => x.Children.Count == 0).Select(x => x.Path).ShouldBe(
                ["/welcome", "/administration/identity/security-logs", "/system/notifications", "/administration/audit-logs"]);
        }
    }

    [Fact]
    public async Task Create_Menu_Requires_Path()
    {
        await CleanMenusAsync();
        await Should.ThrowAsync<BusinessException>(async () =>
        {
            await _menuAppService.CreateAsync(new MenuCreateDto
            {
                Type = MenuTypeEnum.Menu,
                Title = "无路径菜单"
            });
        });
    }

    [Fact]
    public async Task Create_Should_Reject_Duplicate_Path()
    {
        await CleanMenusAsync();
        var first = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Menu,
            Title = "页面一",
            Path = "/x/one"
        });

        await Should.ThrowAsync<BusinessException>(async () =>
        {
            await _menuAppService.CreateAsync(new MenuCreateDto
            {
                Type = MenuTypeEnum.Menu,
                Title = "页面二",
                Path = "/x/one"
            });
        });
    }

    [Fact]
    public async Task Buttons_Should_Persist_Order_Respect_Version_And_Restore_Module_Defaults()
    {
        await CleanMenusAsync();
        var page = await CreateMenuAsync("菜单", "/administration/menus?tab=1");
        async Task<MenuTreeDto> Read() => (await _menuAppService.GetTreeAsync()).Items.Single();
        Task Write(MenuTreeDto current, string[]? names) =>
            _menuAppService.UpdateButtonsAsync(page.Id, new MenuButtonsUpdateDto
            {
                PermissionNames = names,
                ConcurrencyStamp = current.ConcurrencyStamp!
            });

        var initial = await Read();
        var defaults = initial.AvailableButtonNames.ShouldNotBeNull();
        defaults.ShouldContain(MenuKeys.Delete);
        initial.PagePermissionNames.ShouldBe(defaults);
        await Write(initial, [MenuKeys.Update, MenuKeys.Create]);
        await Should.ThrowAsync<AbpDbConcurrencyException>(() => Write(initial, null));
        var changed = await Read();
        changed.ConcurrencyStamp.ShouldNotBe(initial.ConcurrencyStamp);
        changed.PagePermissionNames.ShouldBe([MenuKeys.Update, MenuKeys.Create]);
        changed.AvailableButtonNames.ShouldBe(defaults);
        (await _myMenuAppService.GetAsync()).Items.Single().Path.ShouldBe(page.Path);

        await Write(changed, []);
        (await Read()).PagePermissionNames.ShouldBeEmpty();
        await Write(await Read(), null);
        (await Read()).PagePermissionNames.ShouldBe(defaults);

        await Write(await Read(), [MenuKeys.Update]);
        await Write(await Read(), defaults);
        (await WithUnitOfWorkAsync(() => _menuRepository.GetAsync(page.Id))).GetButtonNames().ShouldBeNull();
    }

    [Fact]
    public async Task Explicit_Empty_Buttons_Survive_A_Page_With_No_Current_Definitions()
    {
        await CleanMenusAsync();
        var page = await CreateMenuAsync("自定义页面", "/custom/page");
        await _menuAppService.UpdateButtonsAsync(page.Id, new MenuButtonsUpdateDto
        {
            PermissionNames = [], ConcurrencyStamp = page.ConcurrencyStamp
        });
        var saved = await WithUnitOfWorkAsync(() => _menuRepository.GetAsync(page.Id));
        saved.GetButtonNames().ShouldNotBeNull().ShouldBeEmpty();
        PagePermissionCatalog.OrderedButtons(saved, ["NewAction"]).ShouldBeEmpty();
    }

    [Fact]
    public async Task Buttons_Should_Reject_Invalid_Cross_Page_And_Duplicate_Keys_Without_Changing_Menu()
    {
        await CleanMenusAsync();
        var page = await CreateMenuAsync("菜单", "/administration/menus");
        var catalog = await CreateMenuAsync("目录");
        var tree = (await _menuAppService.GetTreeAsync()).Items;
        tree.Single(item => item.Id == catalog.Id).AvailableButtonNames.ShouldBeNull();
        async Task Reject(Menu target, string[] names)
        {
            var ex = await Should.ThrowAsync<BusinessException>(() => _menuAppService.UpdateButtonsAsync(
                target.Id, new MenuButtonsUpdateDto { PermissionNames = names, ConcurrencyStamp = target.ConcurrencyStamp }));
            ex.Code.ShouldBe(AbpAdminDomainErrorCodes.Menus.MenuInvalidButtons);
        }

        await Reject(catalog, []);
        await Reject(page, [MenuKeys.Create, MenuKeys.Create]);
        await Reject(page, [MenuKeys.Create, "AbpIdentity.Users"]);
        await Reject(page, ["Unknown.Action"]);
        await Reject(page, [MenuKeys.Create.ToLowerInvariant()]);
        await Reject(page, [null!]);
        (await _menuAppService.GetAsync(page.Id)).ConcurrencyStamp.ShouldBe(page.ConcurrencyStamp);
    }

    [Fact]
    public async Task Tenant_Button_Configuration_Is_Copied_Once_And_Kept_Separate()
    {
        await CleanMenusAsync();
        var page = await CreateMenuAsync("菜单", "/administration/menus");
        await _menuAppService.UpdateButtonsAsync(page.Id, new MenuButtonsUpdateDto
        {
            PermissionNames = [MenuKeys.Create], ConcurrencyStamp = page.ConcurrencyStamp
        });
        var host = (await _menuAppService.GetTreeAsync()).Items.Single();
        using (_currentTenant.Change(await CreateMenuTenantAsync()))
        {
            await _myMenuAppService.GetAsync();
            var tenant = (await _menuAppService.GetTreeAsync()).Items.Single();
            tenant.PagePermissionNames.ShouldBe([MenuKeys.Create]);
            tenant.Id.ShouldNotBe(host.Id);
            var input = new MenuButtonsUpdateDto { PermissionNames = [], ConcurrencyStamp = host.ConcurrencyStamp! };
            var ex = await Should.ThrowAsync<BusinessException>(() => _menuAppService.UpdateButtonsAsync(host.Id, input));
            ex.Code.ShouldBe(AbpAdminDomainErrorCodes.Menus.MenuNotFound);
            input.ConcurrencyStamp = tenant.ConcurrencyStamp!;
            await _menuAppService.UpdateButtonsAsync(tenant.Id, input);
            (await _menuAppService.GetTreeAsync()).Items.Single().PagePermissionNames.ShouldBeEmpty();
        }
        (await _menuAppService.GetTreeAsync()).Items.Single().PagePermissionNames.ShouldBe([MenuKeys.Create]);
    }

    [Fact]
    public async Task Template_upgrade_does_not_recreate_children_beneath_a_repurposed_directory()
    {
        await CleanMenusAsync();
        var directory = await CreateMenuAsync("自定义页面", "/standalone-page");
        await WithUnitOfWorkAsync(async () =>
        {
            var current = await _menuRepository.GetAsync(directory.Id);
            current.SetTemplate("administration", 2, false);
            await _menuRepository.UpdateAsync(current);
        });
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        await WithUnitOfWorkAsync(async () =>
        {
            (await _menuRepository.AnyAsync(menu => menu.ParentId == directory.Id)).ShouldBeFalse();
            (await _menuRepository.GetAsync(directory.Id)).Path.ShouldBe("/standalone-page");
        });
    }

    [Fact]
    public async Task Cannot_move_a_subtree_below_the_depth_limit_or_form_a_deep_cycle()
    {
        await CleanMenusAsync();
        var root = await CreateMenuAsync("根");
        var last = root;
        await WithUnitOfWorkAsync(async () =>
        {
            for (var level = 2; level <= MenuConsts.MaxTreeDepth; level++)
            {
                last = new Menu(Guid.NewGuid(), null, last.Id, MenuTypeEnum.Catalog, $"目录{level}");
                await _menuRepository.InsertAsync(last);
            }
        });
        var input = new MenuCreateDto { ParentId = last.Id, Type = MenuTypeEnum.Catalog, Title = "超深" };
        await Should.ThrowAsync<BusinessException>(() => _menuAppService.CreateAsync(input));
        await Should.ThrowAsync<BusinessException>(() => _menuAppService.UpdateAsync(root.Id,
            new MenuUpdateDto { ParentId = last.Id, Type = MenuTypeEnum.Catalog, Title = "环" }));
        (await _menuAppService.GetAsync(root.Id)).ParentId.ShouldBeNull();
    }

    [Fact]
    public async Task New_Children_Need_A_Directory_And_Preexisting_Page_Parents_Allow_Ordinary_Edits()
    {
        await CleanMenusAsync();
        var page = await CreateMenuAsync("页面", "/old-page");
        var directory = await CreateMenuAsync("目录");
        await Should.ThrowAsync<BusinessException>(() => _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = (MenuTypeEnum)3, Title = "按钮", Path = "/button"
        }));
        await Should.ThrowAsync<BusinessException>(() => _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Menu, Title = "子页面", ParentId = page.Id, Path = "/child"
        }));
        var child = new Menu(_guidGenerator.Create(), null, page.Id, MenuTypeEnum.Menu, "原有子页面", path: "/child");
        await WithUnitOfWorkAsync(() => _menuRepository.InsertAsync(child));
        var edit = new MenuUpdateDto { Type = child.Type, Title = "改名", Path = child.Path, ParentId = page.Id };
        (await _menuAppService.UpdateAsync(child.Id, edit)).Title.ShouldBe("改名");
        edit.ParentId = directory.Id;
        await _menuAppService.UpdateAsync(child.Id, edit);
        var error = await Should.ThrowAsync<BusinessException>(() => _menuAppService.UpdateAsync(directory.Id,
            new MenuUpdateDto { Type = MenuTypeEnum.Menu, Title = "改为菜单", Path = "/converted" }));
        error.Code.ShouldBe(AbpAdminDomainErrorCodes.Menus.MenuHasChildren);
    }

    [Fact]
    public async Task Update_Should_Reject_Stale_ConcurrencyStamp()
    {
        await CleanMenusAsync();
        var menu = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Menu,
            Title = "并发测试页",
            Path = "/x/concurrent"
        });

        var staleStamp = menu.ConcurrencyStamp;
        await _menuAppService.UpdateAsync(menu.Id, new MenuUpdateDto
        {
            Type = MenuTypeEnum.Menu,
            Title = "先保存的人",
            Path = "/x/concurrent",
            ConcurrencyStamp = staleStamp
        });

        await Should.ThrowAsync<AbpDbConcurrencyException>(async () =>
        {
            await _menuAppService.UpdateAsync(menu.Id, new MenuUpdateDto
            {
                Type = MenuTypeEnum.Menu,
                Title = "后保存但被拒绝的人",
                Path = "/x/concurrent",
                ConcurrencyStamp = staleStamp
            });
        });

        (await _menuAppService.GetAsync(menu.Id)).Title.ShouldBe("先保存的人");

        var latest = await _menuAppService.GetAsync(menu.Id);
        latest.ConcurrencyStamp.ShouldNotBeNull();
        latest.ConcurrencyStamp.ShouldNotBe(staleStamp);
        await _menuAppService.UpdateAsync(menu.Id, new MenuUpdateDto
        {
            Type = MenuTypeEnum.Menu,
            Title = "带新戳的更新",
            Path = "/x/concurrent",
            ConcurrencyStamp = latest.ConcurrencyStamp
        });
        (await _menuAppService.GetAsync(menu.Id)).Title.ShouldBe("带新戳的更新");

        await _menuAppService.UpdateAsync(menu.Id, new MenuUpdateDto
        {
            Type = MenuTypeEnum.Menu,
            Title = "旧客户端无戳更新",
            Path = "/x/concurrent"
        });
        (await _menuAppService.GetAsync(menu.Id)).Title.ShouldBe("旧客户端无戳更新");
    }

    [Fact]
    public async Task EnsureTenantMenusAsync_Should_Commit_Copy_Inside_Lock()
    {
        await CleanMenusAsync();
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());

        var tenantId = await CreateMenuTenantAsync();
        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                using var callerUow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
                await _menuManager.EnsureTenantMenusAsync(tenantId);
            });
        }

        (await WithUnitOfWorkAsync(() => _menuRepository.GetCountAsync())).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Delete_With_Children_Should_Throw()
    {
        await CleanMenusAsync();
        var catalog = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Catalog,
            Title = "目录",
            Path = "/x"
        });
        await _menuAppService.CreateAsync(new MenuCreateDto
        {
            ParentId = catalog.Id,
            Type = MenuTypeEnum.Menu,
            Title = "子页",
            Path = "/x/child"
        });

        await Should.ThrowAsync<BusinessException>(async () => await _menuAppService.DeleteAsync(catalog.Id));
    }

    [Fact]
    public async Task External_Link_Path_Rejected()
    {
        await CleanMenusAsync();
        foreach (var badPath in new[] { "//evil.com/phish", "https://evil.com", "javascript:alert(1)", "relative/path" })
        {
            await Should.ThrowAsync<BusinessException>(async () =>
            {
                await _menuAppService.CreateAsync(new MenuCreateDto
                {
                    Type = MenuTypeEnum.Menu,
                    Title = "外链",
                    Path = badPath
                });
            }, $"path 应被拒绝：{badPath}");
        }
    }

    [Fact]
    public async Task Host_Only_Permission_Binding_Rejected_For_Tenant()
    {
        await CleanMenusAsync();
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await Should.ThrowAsync<BusinessException>(async () =>
            {
                await _menuAppService.CreateAsync(new MenuCreateDto
                {
                    Type = MenuTypeEnum.Menu,
                    Title = "宿主权限菜单",
                    Path = "/tenant/host-only",
                    PermissionName = "AbpAdmin.TenantPackages"
                });
            });
        }
    }

    [Fact]
    public async Task Parent_Cycle_Rejected_And_Recreate_Same_Path_After_Delete_Works()
    {
        await CleanMenusAsync();
        var catalog = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Catalog,
            Title = "目录",
            Path = "/cycle"
        });
        var child = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            ParentId = catalog.Id,
            Type = MenuTypeEnum.Menu,
            Title = "子页",
            Path = "/cycle/child"
        });

        await Should.ThrowAsync<BusinessException>(async () =>
        {
            await _menuAppService.UpdateAsync(catalog.Id, new MenuUpdateDto
            {
                ParentId = catalog.Id,
                Type = MenuTypeEnum.Catalog,
                Title = "目录",
                Path = "/cycle",
            });
        });

        await Should.ThrowAsync<BusinessException>(async () =>
        {
            await _menuAppService.UpdateAsync(catalog.Id, new MenuUpdateDto
            {
                ParentId = child.Id,
                Type = MenuTypeEnum.Catalog,
                Title = "目录",
                Path = "/cycle",
            });
        });

        await _menuAppService.DeleteAsync(child.Id);
        var recreated = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            ParentId = catalog.Id,
            Type = MenuTypeEnum.Menu,
            Title = "子页重建",
            Path = "/cycle/child",
        });
        recreated.Path.ShouldBe("/cycle/child");
    }

    [Fact]
    public async Task Permission_Bound_Menu_Visible_Under_Always_Allow_Checker()
    {
        await CleanMenusAsync();
        var permissionMenu = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Menu,
            Title = "权限绑定页",
            Path = "/perm-bound",
            PermissionName = "AbpAdmin.Menus"
        });

        var myMenu = await _myMenuAppService.GetAsync();
        var paths = Flatten(myMenu.Items).Select(x => x.Path).ToList();

        paths.ShouldContain(permissionMenu.Path);
    }

    [Fact]
    public async Task MyMenu_Unbound_And_Abp_Permission_Granted_Nodes_Are_Visible()
    {
        await CleanMenusAsync();
        var publicMenu = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Menu,
            Title = "公开页",
            Path = "/pub"
        });
        var controlled = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Menu,
            Title = "权限绑定页",
            Path = "/pub/controlled",
            PermissionName = "AbpAdmin.Menus"
        });
        var myMenu = await _myMenuAppService.GetAsync();
        var paths = Flatten(myMenu.Items).Select(x => x.Path).ToList();

        paths.ShouldContain(publicMenu.Path);
        paths.ShouldContain(controlled.Path);
    }

    [Fact]
    public async Task MyMenu_Permission_Bound_Node_Hidden_When_Abp_Permission_Denied()
    {
        await CleanMenusAsync();
        var permissionMenu = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Menu,
            Title = "缺少权限的菜单",
            Path = "/permission-denied",
            PermissionName = "AbpAdmin.Menus"
        });
        var publicMenu = await CreateMenuAsync("登录可见菜单", "/public-menu");
        var checker = Substitute.For<IPermissionChecker>();
        checker.IsGrantedAsync(Arg.Any<string[]>()).Returns(call =>
        {
            var grants = new MultiplePermissionGrantResult();
            foreach (var name in call.Arg<string[]>())
            {
                grants.Result[name] = PermissionGrantResult.Prohibited;
            }
            return Task.FromResult(grants);
        });
        var service = new MyMenuAppService(_menuManager, checker)
        {
            LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
        };
        var myMenu = await WithUnitOfWorkAsync(() => service.GetAsync());
        var paths = Flatten(myMenu.Items).Select(x => x.Path).ToList();

        paths.ShouldNotContain(permissionMenu.Path);
        paths.ShouldContain(publicMenu.Path);
    }

    [Theory]
    [InlineData("AbpAdmin.Collection.Collections", new[]
    {
        "/welcome", "/business", "/operations/payments", "/financial-management", "/user-funds", "/collection/member-funds", "/web3/operations"
    })]
    [InlineData("AbpAdmin.Collection.Payments.View", new[]
    {
        "/welcome", "/business", "/operations/payments"
    })]
    [InlineData("AbpAdmin.Members", new[] { "/welcome", "/business", "/administration/members" })]
    [InlineData("AbpIdentity.Users", new[] { "/welcome", "/administration/identity", "/administration/identity/users" })]
    [InlineData("AbpAdmin.Menus", new[] { "/welcome", "/administration/identity", "/administration/menus" })]
    [InlineData("AbpTenantManagement.Tenants", new[] { "/welcome", "/administration/saas", "/administration/saas/tenants" })]
    [InlineData("AbpAdmin.Ordering.Orders", new[] { "/welcome", "/business", "/collection/orders" })]
    [InlineData("AbpAdmin.Ordering.Orders.ViewAll", new[] { "/welcome", "/business", "/collection/orders" })]
    [InlineData("SettingUi.ShowSettingPage", new[]
    {
        "/welcome", "/administration/identity", "/administration/openiddict",
        "/administration/identity/security-logs", "/administration/saas", "/administration/saas/tenants",
        "/administration", "/administration/notifications", "/system/notifications",
        "/business", "/collection/orders", "/operations/payments", "/financial-management",
        "/user-funds", "/collection/withdrawals", "/web3/operations", "/finance", "/finance/overview",
        "/system", "/system/audit", "/administration/audit-logs"
    })]
    [InlineData("AbpAdmin.Collection.Network.Admin", new[]
    {
        "/welcome", "/business", "/operations/payments", "/financial-management", "/user-funds", "/collection/withdrawals", "/web3/operations"
    })]
    [InlineData("AbpAdmin.Collection.WithdrawAdmin", new[]
    {
        "/welcome", "/financial-management", "/user-funds", "/collection/withdrawals", "/web3/operations"
    })]
    [InlineData("AbpAdmin.Collection.BalanceAdjustments.View", new[]
    {
        "/welcome", "/financial-management", "/user-funds", "/finance/balance-adjustments"
    })]
    [InlineData("Finance.BizDoc.View", new[] { "/welcome", "/financial-management", "/finance", "/finance/biz-docs" })]
    [InlineData("Finance.Voucher.View", new[] { "/welcome", "/financial-management", "/finance", "/finance/vouchers" })]
    [InlineData("Finance.Adjust.Create", new[] { "/welcome", "/financial-management", "/finance", "/finance/vouchers" })]
    [InlineData("Finance.Adjust.Submit", new[] { "/welcome", "/financial-management", "/finance", "/finance/vouchers" })]
    [InlineData("Finance.Adjust.Approve", new[] { "/welcome", "/financial-management", "/finance", "/finance/vouchers" })]
    [InlineData("Finance.Adjust.Reject", new[] { "/welcome", "/financial-management", "/finance", "/finance/vouchers" })]
    [InlineData("Finance.Adjust.Reverse", new[] { "/welcome", "/financial-management", "/finance", "/finance/vouchers" })]
    [InlineData("Finance.Rule.View", new[] { "/welcome", "/financial-management", "/finance", "/finance/overview" })]
    [InlineData("Finance.Period.View", new[] { "/welcome", "/financial-management", "/finance", "/finance/overview" })]
    [InlineData("Finance.Account.Manage", new[] { "/welcome", "/financial-management", "/finance", "/finance/overview" })]
    [InlineData("AbpAdmin.Languages", new[] { "/welcome", "/administration", "/administration/localization", "/administration/localization/languages" })]
    [InlineData("SettingManagement.TimeZone", new[] { "/welcome", "/administration", "/administration/localization", "/administration/localization/languages" })]
    [InlineData("SettingManagement.Emailing", new[] { "/welcome", "/administration", "/administration/notifications", "/system/notifications" })]
    [InlineData("AbpAdmin.Webhooks.Subscriptions", new[] { "/welcome", "/administration", "/configuration/integrations", "/administration/webhooks" })]
    [InlineData("AbpAdmin.Webhooks.SendRecords", new[] { "/welcome", "/administration", "/configuration/integrations", "/administration/webhooks" })]
    [InlineData("AbpAdmin.ModuleManagement", new[] { "/welcome", "/administration", "/administration/modules" })]
    [InlineData("No.Permissions.Granted", new[] { "/welcome" })]
    public async Task MyMenu_Shows_Only_Workspace_Entries_Available_To_The_Current_Role(
        string grantedPermission, string[] expectedPaths)
    {
        await CleanMenusAsync();
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());

        var checker = Substitute.For<IPermissionChecker>();
        checker.IsGrantedAsync(Arg.Any<string[]>()).Returns(call =>
        {
            var grants = new MultiplePermissionGrantResult();
            foreach (var name in call.Arg<string[]>())
            {
                grants.Result[name] = name == grantedPermission
                    ? PermissionGrantResult.Granted
                    : PermissionGrantResult.Prohibited;
            }

            return Task.FromResult(grants);
        });
        var service = new MyMenuAppService(_menuManager, checker)
        {
            LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
        };

        var myMenu = await WithUnitOfWorkAsync(() => service.GetAsync());
        Flatten(myMenu.Items).Select(x => x.Path).ShouldBe(expectedPaths);
    }

    [Fact]
    public async Task MyMenu_Disabled_Subtree_Removed_And_Hidden_Node_Children_Bubble_Up()
    {
        await CleanMenusAsync();
        var disabledCatalog = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Catalog,
            Title = "停用目录",
            Path = "/disabled"
        });
        await _menuAppService.CreateAsync(new MenuCreateDto
        {
            ParentId = disabledCatalog.Id,
            Type = MenuTypeEnum.Menu,
            Title = "停用目录子页",
            Path = "/disabled/child"
        });
        await _menuAppService.UpdateAsync(disabledCatalog.Id, new MenuUpdateDto
        {
            Type = MenuTypeEnum.Catalog,
            Title = "停用目录",
            Path = "/disabled",
            IsEnabled = false
        });

        var hiddenCatalog = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Catalog,
            Title = "隐藏目录",
            Path = "/hidden",
            IsHide = true
        });
        var child = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            ParentId = hiddenCatalog.Id,
            Type = MenuTypeEnum.Menu,
            Title = "隐藏目录子页",
            Path = "/hidden/child"
        });

        var myMenu = await _myMenuAppService.GetAsync();
        var paths = Flatten(myMenu.Items).Select(x => x.Path).ToList();

        paths.ShouldNotContain("/disabled");
        paths.ShouldNotContain("/disabled/child");
        paths.ShouldNotContain("/hidden");
        paths.ShouldContain(child.Path);
        myMenu.Items.Any(x => x.Path == child.Path).ShouldBeTrue();
    }

    [Fact]
    public async Task MyMenu_Empty_Catalog_Folded()
    {
        await CleanMenusAsync();
        var catalog = await _menuAppService.CreateAsync(new MenuCreateDto
        {
            Type = MenuTypeEnum.Catalog,
            Title = "空目录",
            Path = "/empty-catalog"
        });

        var myMenu = await _myMenuAppService.GetAsync();
        Flatten(myMenu.Items).Select(x => x.Path).ShouldNotContain(catalog.Path);
    }

    [Fact]
    public async Task Tenant_Should_Get_Lazy_Copy_And_Isolated()
    {
        await CleanMenusAsync();
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());

        var tenantId = await CreateMenuTenantAsync();
        using (_currentTenant.Change(tenantId))
        {
            var myMenu = await _myMenuAppService.GetAsync();
            var paths = Flatten(myMenu.Items).Select(x => x.Path).ToList();
            paths.ShouldContain("/system/server-monitor");
            paths.ShouldNotContain("/collection/orders");
            paths.ShouldNotContain("/administration/settings");
            paths.ShouldNotContain("/operations/payments");
            paths.ShouldNotContain("/configuration/payments");
            paths.ShouldNotContain("/collection/order-settings");
            paths.ShouldNotContain("/collection/settings");
            paths.ShouldNotContain("/web3/rules");
            paths.ShouldNotContain("/web3/operations");
            paths.ShouldNotContain("/web3/config");
            paths.ShouldNotContain("/finance/settings");
            paths.ShouldNotContain("/collection/member-funds");
            paths.ShouldNotContain("/collection/network");
            paths.ShouldNotContain("/alipay/settings");
            paths.ShouldNotContain("/wechat/settings");
            paths.ShouldNotContain("/stripe/settings");
            paths.ShouldNotContain("/current-session");

            await WithUnitOfWorkAsync(async () =>
            {
                var serverMonitor = (await _menuRepository.GetListAsync(x => x.Path == "/system/server-monitor")).First();
                await _menuRepository.DeleteAsync(serverMonitor);
            });
        }

        using (_dataFilter.Disable<IMultiTenant>())
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var hostNode = await _menuRepository.FirstOrDefaultAsync(x => x.TenantId == null && x.Path == "/system/server-monitor");
                hostNode.ShouldNotBeNull();
            });
        }
    }

    [Fact]
    public async Task A_missing_tenant_cannot_receive_the_full_host_template()
    {
        await CleanMenusAsync();
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());
        var missing = Guid.NewGuid();
        await Should.ThrowAsync<InvalidOperationException>(() =>
            WithUnitOfWorkAsync(() => _menuManager.EnsureTenantMenusAsync(missing)));
        using (_currentTenant.Change(missing))
        {
            await Should.ThrowAsync<Volo.Abp.Domain.Entities.EntityNotFoundException>(() =>
                WithUnitOfWorkAsync(() => _menuManager.EnsureTenantMenusAsync(missing)));
            (await WithUnitOfWorkAsync(() => _menuRepository.GetCountAsync())).ShouldBe(0);
        }
    }

    [Fact]
    public async Task Tenant_Deleted_Should_Clear_SeededCheckCache_And_Allow_Recopy()
    {
        await CleanMenusAsync();
        await WithUnitOfWorkAsync(() => _menuManager.SeedHostTemplateAsync());

        var tenant = await GetRequiredService<Volo.Abp.TenantManagement.ITenantManager>()
            .CreateAsync($"menu-cache-{Guid.NewGuid():N}"[..30]);
        await WithUnitOfWorkAsync(() => GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>().InsertAsync(tenant));

        using (_currentTenant.Change(tenant.Id))
        {
            await WithUnitOfWorkAsync(() => _menuManager.EnsureTenantMenusAsync(tenant.Id));
            var seededCount = await WithUnitOfWorkAsync(() => _menuRepository.GetCountAsync());
            seededCount.ShouldBeGreaterThan(0);
        }

        await GetRequiredService<TenantDeletedMenuSeededCacheInvalidator>()
            .HandleEventAsync(
                new Volo.Abp.Domain.Entities.Events.EntityDeletedEventData<Volo.Abp.TenantManagement.Tenant>(tenant));

        using (_currentTenant.Change(tenant.Id))
        {
            await WithUnitOfWorkAsync(() => _menuRepository.HardDeleteAsync(x => true));

            await WithUnitOfWorkAsync(() => _menuManager.EnsureTenantMenusAsync(tenant.Id));
            var recopiedCount = await WithUnitOfWorkAsync(() => _menuRepository.GetCountAsync());
            recopiedCount.ShouldBeGreaterThan(0);
        }
    }

    private static System.Collections.Generic.List<MyMenuItemDto> Flatten(
        System.Collections.Generic.IReadOnlyList<MyMenuItemDto> items)
    {
        var result = new System.Collections.Generic.List<MyMenuItemDto>();
        void Walk(System.Collections.Generic.IEnumerable<MyMenuItemDto> list)
        {
            foreach (var item in list)
            {
                result.Add(item);
                Walk(item.Children);
            }
        }

        Walk(items);
        return result;
    }

}
