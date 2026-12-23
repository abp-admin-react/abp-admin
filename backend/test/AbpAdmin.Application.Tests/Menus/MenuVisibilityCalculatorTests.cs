using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NSubstitute;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace AbpAdmin.Menus;

public class MenuVisibilityCalculatorTests
{
    private static Menu NewMenu(
        Guid id,
        Guid? parentId = null,
        MenuTypeEnum type = MenuTypeEnum.Menu,
        string? path = null,
        bool isHide = false,
        bool isEnabled = true,
        string? permissionName = null,
        int orderNo = MenuConsts.DefaultOrderNo)
    {
        var finalPath = path ?? $"/{id:N}";
        return new Menu(id, tenantId: null, parentId, type, finalPath, null, finalPath,
            null, orderNo, isHide, isEnabled, permissionName);
    }

    private static List<MyMenuItemDto> Build(
        List<Menu> menus,
        string[]? grantedPermissions = null)
    {
        return MenuVisibilityCalculator.Build(
            menus,
            grantedPermissions?.ToHashSet() ?? new HashSet<string>());
    }

    private static List<string> FlattenPaths(List<MyMenuItemDto> items)
    {
        var result = new List<string>();
        void Walk(IEnumerable<MyMenuItemDto> list)
        {
            foreach (var item in list)
            {
                result.Add(item.Path!);
                Walk(item.Children);
            }
        }

        Walk(items);
        return result;
    }

    [Fact]
    public void Public_Node_Visible_Without_Any_Grant()
    {
        var menu = NewMenu(Guid.NewGuid());
        var tree = Build(new List<Menu> { menu });

        FlattenPaths(tree).ShouldContain(menu.Path);
    }

    [Fact]
    public void Permission_Bound_Node_Visible_Only_When_Granted()
    {
        var grantedMenu = NewMenu(Guid.NewGuid(), permissionName: "AbpAdmin.Menus");
        var deniedMenu = NewMenu(Guid.NewGuid(), permissionName: "AbpAdmin.Other");

        var tree = Build(
            new List<Menu> { grantedMenu, deniedMenu },
            grantedPermissions: new[] { "AbpAdmin.Menus" });

        var paths = FlattenPaths(tree);
        paths.ShouldContain(grantedMenu.Path);
        paths.ShouldNotContain(deniedMenu.Path);
    }

    [Fact]
    public void Permission_Filtered_Ancestor_Does_Not_Hide_Granted_Descendant()
    {
        var catalog = NewMenu(Guid.NewGuid(), type: MenuTypeEnum.Catalog,
            path: "/parent", permissionName: "AbpAdmin.Parent");
        var child = NewMenu(Guid.NewGuid(), parentId: catalog.Id,
            path: "/parent/child", permissionName: "AbpAdmin.Child");

        var tree = Build(new List<Menu> { catalog, child }, new[] { "AbpAdmin.Child" });

        tree.Count.ShouldBe(1);
        tree[0].Path.ShouldBe(child.Path);
        tree[0].Children.ShouldBeEmpty();
    }

    [Fact]
    public void Catalog_With_Only_Permission_Denied_Children_Is_Folded()
    {
        var catalog = NewMenu(Guid.NewGuid(), type: MenuTypeEnum.Catalog, path: "/parent");
        var child = NewMenu(Guid.NewGuid(), parentId: catalog.Id,
            path: "/parent/child", permissionName: "AbpAdmin.Child");

        Build(new List<Menu> { catalog, child }).ShouldBeEmpty();
    }

    [Fact]
    public void Disabled_Ancestor_Removes_Whole_Subtree()
    {
        var disabledCatalog = NewMenu(Guid.NewGuid(), type: MenuTypeEnum.Catalog, path: "/disabled", isEnabled: false);
        var child = NewMenu(Guid.NewGuid(), parentId: disabledCatalog.Id, path: "/disabled/child");

        var paths = FlattenPaths(Build(new List<Menu> { disabledCatalog, child }));
        paths.ShouldNotContain("/disabled");
        paths.ShouldNotContain("/disabled/child");
    }

    [Fact]
    public void Hidden_Node_Drops_Self_And_Children_Bubble_Up()
    {
        var hiddenCatalog = NewMenu(Guid.NewGuid(), type: MenuTypeEnum.Catalog, path: "/hidden", isHide: true);
        var child = NewMenu(Guid.NewGuid(), parentId: hiddenCatalog.Id, path: "/hidden/child");

        var tree = Build(new List<Menu> { hiddenCatalog, child });

        var paths = FlattenPaths(tree);
        paths.ShouldNotContain("/hidden");
        paths.ShouldContain("/hidden/child");
        tree.Any(x => x.Path == "/hidden/child").ShouldBeTrue();
    }

    [Theory]
    [InlineData("/root/mid/leaf")]
    [InlineData("/root/mid/leaf?view=active")]
    [InlineData("/root/mid/leaf#details")]
    public void Hidden_Menu_Children_Attach_To_Nearest_Visible_Ancestor(string path)
    {
        var root = NewMenu(Guid.NewGuid(), type: MenuTypeEnum.Catalog, path: "/root");
        var mid = NewMenu(Guid.NewGuid(), parentId: root.Id, type: MenuTypeEnum.Catalog, path: "/root/mid", isHide: true);
        var leaf = NewMenu(Guid.NewGuid(), parentId: mid.Id, path: path);

        var tree = Build(new List<Menu> { root, mid, leaf });
        var role = MenuVisibilityCalculator.BuildRolePermissionTree([root, mid, leaf],
            new Dictionary<string, string?> { ["View"] = null }, [Page("/root/mid/leaf", "View")]);

        tree.Single().Path.ShouldBe("/root");
        tree.Single().Children.Single().Path.ShouldBe(path);
        role.Single().Id.ShouldBe(root.Id);
        var page = role.Single().Children.Single();
        page.Path.ShouldBe(path);
        page.PrimaryPermissionNames.ShouldBe(["View"]);
    }

    [Fact]
    public void Empty_Catalog_Folded()
    {
        var catalog = NewMenu(Guid.NewGuid(), type: MenuTypeEnum.Catalog, path: "/empty");
        var menu = NewMenu(Guid.NewGuid(), path: "/sibling");

        var tree = Build(new List<Menu> { catalog, menu });

        FlattenPaths(tree).ShouldNotContain("/empty");
        FlattenPaths(tree).ShouldContain("/sibling");
    }

    [Fact]
    public void Catalog_With_Visible_Descendant_Kept()
    {
        var catalog = NewMenu(Guid.NewGuid(), type: MenuTypeEnum.Catalog, path: "/keep");
        var child = NewMenu(Guid.NewGuid(), parentId: catalog.Id, path: "/keep/child");

        var tree = Build(new List<Menu> { catalog, child });

        tree.Count.ShouldBe(1);
        tree[0].Path.ShouldBe("/keep");
        tree[0].Children[0].Path.ShouldBe("/keep/child");
    }

    [Fact]
    public void Broken_Parent_Chain_Hides_Node()
    {
        var orphan = new Menu(Guid.NewGuid(), null, Guid.NewGuid(), MenuTypeEnum.Menu, "孤儿", null, "/orphan");
        var paths = FlattenPaths(Build(new List<Menu> { orphan }));
        paths.ShouldNotContain("/orphan");
    }

    [Fact]
    public void Siblings_Sorted_By_OrderNo_Then_Title()
    {
        var a = NewMenu(Guid.NewGuid(), path: "/a", orderNo: 20);
        var b = NewMenu(Guid.NewGuid(), path: "/b", orderNo: 10);
        var c = NewMenu(Guid.NewGuid(), path: "/c", orderNo: 10, type: MenuTypeEnum.Menu);

        var tree = Build(new List<Menu> { a, b, c });
        tree.Select(x => x.Path).ShouldBe(new[] { "/b", "/c", "/a" });
    }

    [Fact]
    public void Role_Navigation_Serializes_The_Actual_Sidebar_Conditions_Separately_From_Page_Actions()
    {
        var menu = NewMenu(Guid.NewGuid(), path: "/people", permissionName: "Gate");
        menu.SetAnyPermissionNames(["View", "ViewTeam"]);
        var available = new Dictionary<string, string?>
        {
            ["Gate"] = null, ["View"] = null, ["ViewTeam"] = null, ["Edit"] = "View"
        };
        var tree = MenuVisibilityCalculator.BuildRolePermissionTree([menu], available, [Page("/people", "View")],
            describedPermissions: new HashSet<string> { "Gate" });

        var result = JsonSerializer.SerializeToElement(tree.Single(), JsonSerializerOptions.Web);
        result.GetProperty("permissionNames").Deserialize<string[]>().ShouldBe(["View", "Edit"]);
        var visibility = result.GetProperty("visibility");
        visibility.GetProperty("requiredPermissionName").GetString().ShouldBe("Gate");
        visibility.GetProperty("anyPermissionNames").Deserialize<string[]>().ShouldBe(["View", "ViewTeam"]);
        visibility.GetProperty("hasOtherConditions").GetBoolean().ShouldBeFalse();

        Build([menu], ["Gate", "Edit"]).ShouldBeEmpty();
        Build([menu], ["ViewTeam"]).ShouldBeEmpty();
        Build([menu], ["Gate", "ViewTeam"]).ShouldHaveSingleItem();
    }

    [Fact]
    public void Role_Navigation_Keeps_Custom_Menus_Whose_Only_Condition_Is_Declared_By_Another_Page()
    {
        var custom = NewMenu(Guid.NewGuid(), path: "/custom", permissionName: "Export");
        var other = NewMenu(Guid.NewGuid(), path: "/other");
        other.SetAnyPermissionNames(["Export"]);
        var hidden = NewMenu(Guid.NewGuid(), path: "/hidden", permissionName: "Export", isHide: true);
        var unavailable = NewMenu(Guid.NewGuid(), path: "/blocked", permissionName: "Missing");
        var tree = MenuVisibilityCalculator.BuildRolePermissionTree(
            [custom, other, hidden, unavailable], new Dictionary<string, string?> { ["Export"] = null },
            [], [new RolePermissionPageBinding("Export", "/people")], new HashSet<string> { "Export" });

        tree.Count.ShouldBe(2);
        tree.Single(item => item.Id == custom.Id).Visibility.RequiredPermissionName.ShouldBe("Export");
        tree.Single(item => item.Id == other.Id).Visibility.AnyPermissionNames.ShouldBe(["Export"]);
        tree.SelectMany(item => item.PermissionNames).ShouldBeEmpty();
    }

    [Fact]
    public void Page_Buttons_Exclude_Disabled_And_User_Only_Permissions_And_Respect_Tenant_Side()
    {
        var group = new PermissionDefinitionContext(Substitute.For<IServiceProvider>()).AddGroup("Test");
        PermissionDefinition[] definitions =
        [
            group.AddPermission("Both"),
            group.AddPermission("Tenant", multiTenancySide: MultiTenancySides.Tenant),
            group.AddPermission("Host", multiTenancySide: MultiTenancySides.Host),
            group.AddPermission("Roles").WithProviders(RolePermissionValueProvider.ProviderName),
            group.AddPermission("Direct").WithProviders(UserPermissionValueProvider.ProviderName),
            group.AddPermission("Disabled", isEnabled: false)
        ];
        PagePermissionCatalog.RoleDefinitions(definitions, MultiTenancySides.Host).Keys.ToArray()
            .ShouldBe(["Both", "Host", "Roles"]);
        PagePermissionCatalog.RoleDefinitions(definitions, MultiTenancySides.Tenant).Keys.ToArray()
            .ShouldBe(["Both", "Tenant", "Roles"]);
    }

    [Fact]
    public void Button_Layout_Is_Per_Menu_And_Filters_Unavailable_Keys_Without_Changing_Visibility()
    {
        var custom = NewMenu(Guid.NewGuid(), path: "/people?scope=staff", permissionName: "View");
        var other = NewMenu(Guid.NewGuid(), path: "/people", permissionName: "View");
        custom.SetButtonNames(["Edit", "Retired", "View", "Edit"]);
        var available = new Dictionary<string, string?> { ["View"] = null, ["Edit"] = "View", ["Delete"] = "View" };
        var permissions = available.Keys.ToLookup(_ => "/people");

        var management = MenuTreeBuilder.Build([custom, other], permissions);
        var role = MenuVisibilityCalculator.BuildRolePermissionTree([custom, other], available, [Page("/people", "View")]);
        var current = management.Single(x => x.Id == custom.Id);
        current.AvailableButtonNames.ShouldBe(["View", "Edit", "Delete"]);
        current.PagePermissionNames.ShouldBe(["Edit", "View"]);
        role.Single(x => x.Id == custom.Id).PermissionNames.ShouldBe(current.PagePermissionNames);
        role.Single(x => x.Id == other.Id).PermissionNames.ShouldBe(current.AvailableButtonNames);
        Build([custom], ["Edit"]).ShouldBeEmpty();
        Build([custom], ["View"]).ShouldHaveSingleItem();

        custom.SetButtonNames([]);
        var empty = MenuVisibilityCalculator.BuildRolePermissionTree([custom], available, [Page("/people", "View")]).Single();
        empty.PermissionNames.ShouldBeEmpty();
        empty.Visibility.RequiredPermissionName.ShouldBe("View");
        Build([custom], ["View"]).ShouldHaveSingleItem();
        MenuTreeBuilder.Build([custom]).Single().AvailableButtonNames.ShouldBeNull();
    }

    [Fact]
    public void Button_Layout_Is_Reset_When_Page_Is_Replaced_Or_Converted_To_A_Directory()
    {
        var menu = NewMenu(Guid.NewGuid(), path: "/people");
        menu.SetButtonNames(["Edit"]);
        menu.SetPath("/people?scope=active");
        menu.GetButtonNames().ShouldBe(["Edit"]);
        menu.SetPath("/orders");
        menu.GetButtonNames().ShouldBeNull();
        menu.SetButtonNames(["Edit"]);
        menu.SetType(MenuTypeEnum.Catalog);
        menu.GetButtonNames().ShouldBeNull();
    }

    [Fact]
    public void Button_Updates_Require_Explicit_Reset_In_The_Json_Payload()
    {
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<MenuButtonsUpdateDto>(
            """{"concurrencyStamp":"test"}""", JsonSerializerOptions.Web));
        var reset = JsonSerializer.Deserialize<MenuButtonsUpdateDto>(
            """{"concurrencyStamp":"test","permissionNames":null}""", JsonSerializerOptions.Web);
        reset.ShouldNotBeNull().PermissionNames.ShouldBeNull();
    }

    [Fact]
    public void Role_Visibility_Does_Not_Use_A_Page_Default_After_A_Menu_Was_Unbound()
    {
        var menu = NewMenu(Guid.NewGuid(), path: "/people");
        var available = new Dictionary<string, string?> { ["View"] = null, ["Edit"] = "View" };

        var item = MenuVisibilityCalculator.BuildRolePermissionTree([menu], available, [Page("/people", "View")]).Single();

        item.PermissionNames.ShouldBe(["View", "Edit"]);
        item.Visibility.RequiredPermissionName.ShouldBeNull();
        item.Visibility.AnyPermissionNames.ShouldBeEmpty();
        item.Visibility.HasOtherConditions.ShouldBeFalse();
        Build([menu]).ShouldHaveSingleItem();
    }

    [Fact]
    public void Role_Navigation_Projects_Only_Returned_Bindings_And_Preserves_Sidebar_Structure()
    {
        var root = NewMenu(Guid.NewGuid(), type: MenuTypeEnum.Catalog, permissionName: "Unavailable.Parent");
        var hidden = NewMenu(Guid.NewGuid(), root.Id, MenuTypeEnum.Catalog, isHide: true);
        var disabled = NewMenu(Guid.NewGuid(), root.Id, MenuTypeEnum.Catalog, isEnabled: false);
        var empty = NewMenu(Guid.NewGuid(), root.Id, MenuTypeEnum.Catalog, permissionName: "View");
        var page = new Menu(Guid.NewGuid(), null, hidden.Id, MenuTypeEnum.Menu, "部门收款", "receipts",
            "/custom/receipts", "wallet", 10, permissionName: "View");
        page.SetTemplate("receipts-contribution", 1, false);
        page.SetAnyPermissionNames(["Unavailable.Alternative", "View", "ViewTeam"]);
        var alternative = NewMenu(Guid.NewGuid(), root.Id, path: "/another", orderNo: 20, permissionName: "Unavailable");
        alternative.SetAnyPermissionNames(["ViewTeam"]);
        var menus = new[]
        {
            alternative, empty, page, hidden, root, disabled,
            NewMenu(Guid.NewGuid(), root.Id, permissionName: "Unavailable"),
            NewMenu(Guid.NewGuid(), disabled.Id, permissionName: "View"),
            NewMenu(Guid.NewGuid(), Guid.NewGuid(), permissionName: "View")
        };

        var available = new Dictionary<string, string?> { ["View"] = null, ["ViewTeam"] = null };
        var tree = MenuVisibilityCalculator.BuildRolePermissionTree(menus, available, []);

        var catalog = tree.ShouldHaveSingleItem();
        catalog.Id.ShouldBe(root.Id);
        catalog.PermissionNames.ShouldBeEmpty();
        catalog.Visibility.RequiredPermissionName.ShouldBeNull();
        catalog.Visibility.HasOtherConditions.ShouldBeTrue();
        catalog.Children.Select(child => child.Id).ShouldBe(new[] { page.Id, alternative.Id });
        var first = catalog.Children[0];
        first.Title.ShouldBe(page.Title);
        first.IsCustomTitle.ShouldBeTrue();
        first.TemplateKey.ShouldBe("receipts-contribution");
        first.Name.ShouldBe(page.Name);
        first.Path.ShouldBe(page.Path);
        first.Icon.ShouldBe(page.Icon);
        first.PermissionNames.ShouldBeEmpty();
        first.Visibility.RequiredPermissionName.ShouldBe("View");
        first.Visibility.AnyPermissionNames.ShouldBe(["View", "ViewTeam"]);
        first.Visibility.HasOtherConditions.ShouldBeTrue();
        catalog.Children[1].PermissionNames.ShouldBeEmpty();
        catalog.Children[1].Visibility.RequiredPermissionName.ShouldBeNull();
        catalog.Children[1].Visibility.HasOtherConditions.ShouldBeTrue();
        MenuVisibilityCalculator.BuildRolePermissionTree(menus, new Dictionary<string, string?>(), []).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("finance-reconcile", "/finance/reconcile/?tab=all", false, true)]
    [InlineData("finance-reconcile", "/unrelated", true, false)]
    [InlineData("finance-overview", "/finance/overview#summary", true, true)]
    [InlineData("finance-overview", "/finance/overview", false, false)]
    public void Role_Visibility_Flags_Only_Applicable_Workspace_Rules(
        string key, string path, bool tenant, bool expected)
    {
        var menu = new Menu(Guid.NewGuid(), tenant ? Guid.NewGuid() : null, null,
            MenuTypeEnum.Menu, "页面", path: path, permissionName: "View");
        menu.SetTemplate(key, 1, false);
        var available = new Dictionary<string, string?> { ["View"] = null };

        var item = MenuVisibilityCalculator.BuildRolePermissionTree([menu], available, []).Single();

        item.Visibility.RequiredPermissionName.ShouldBe("View");
        item.Visibility.HasOtherConditions.ShouldBe(expected);
    }

    [Fact]
    public void Primary_button_follows_declaration_then_surviving_configured_pages_not_sidebar_order()
    {
        var first = NewMenu(Guid.NewGuid(), path: "/main", orderNo: 900);
        var alternate = NewMenu(Guid.NewGuid(), path: "/alternate", orderNo: 1);
        var bookmark = NewMenu(Guid.NewGuid(), path: "/main?tab=detail", orderNo: 2);
        var hidden = NewMenu(Guid.NewGuid(), path: "/hidden", isHide: true);
        var disabled = NewMenu(Guid.NewGuid(), path: "/disabled", isEnabled: false);
        var condition = NewMenu(Guid.NewGuid(), path: "/outside", permissionName: "Show");
        var pages = new[] { alternate, bookmark, disabled, hidden, condition, first };
        var available = new Dictionary<string, string?> { ["Show"] = null, ["Action"] = null, ["Api"] = null };
        RolePermissionPageBinding[] bindings =
        [
            new("Show", "/hidden", "/disabled", "/main", "/alternate"),
            new("Action", "/alternate", "/main"),
            new("Unknown", "/main")
        ];

        Dictionary<Guid, string[]> Owners() =>
            MenuVisibilityCalculator.BuildRolePermissionTree(pages, available, [], bindings)
                .ToDictionary(page => page.Id, page => page.PrimaryPermissionNames);

        var initial = Owners();
        initial[first.Id].ShouldBe(["Show"]);
        initial[alternate.Id].ShouldBe(["Action"]);
        initial[bookmark.Id].ShouldBeEmpty();
        initial[condition.Id].ShouldBeEmpty();
        initial.Values.SelectMany(names => names).Order().ShouldBe(["Action", "Show"]);

        first.SetButtonNames(["Action"]);
        Owners()[bookmark.Id].ShouldBe(["Show"]);
        bookmark.SetButtonNames([]);
        alternate.SetButtonNames(["Action", "Show"]);
        Owners()[alternate.Id].ShouldBe(["Action", "Show"]);
        alternate.SetButtonNames([]);
        var removed = Owners();
        removed[first.Id].ShouldBe(["Action"]);
        removed.Values.SelectMany(names => names).ShouldBe(["Action"]);
    }

    [Fact]
    public void Shared_Resource_Keeps_Its_Primary_Page_When_An_Extension_References_It()
    {
        var roles = NewMenu(Guid.NewGuid(), path: "/roles", orderNo: 2);
        var example = NewMenu(Guid.NewGuid(), path: "/example", orderNo: 1);
        var available = new Dictionary<string, string?> { ["Roles"] = null, ["Edit"] = "Roles" };
        var tree = MenuVisibilityCalculator.BuildRolePermissionTree([example, roles], available,
            [Page("/roles", "Roles")], [new RolePermissionPageBinding("Roles", "/example")]);

        tree.Single(page => page.Id == roles.Id).PrimaryPermissionNames.ShouldBe(["Roles", "Edit"]);
        var reference = tree.Single(page => page.Id == example.Id);
        reference.PermissionNames.ShouldBe(["Roles"]);
        reference.PrimaryPermissionNames.ShouldBeEmpty();
    }

    [Fact]
    public void Role_Navigation_Does_Not_Infer_An_Action_Page_From_A_Shared_Parent()
    {
        var first = NewMenu(Guid.NewGuid(), path: "/one", orderNo: 1, permissionName: "Missing");
        var second = NewMenu(Guid.NewGuid(), path: "/two", orderNo: 2, permissionName: "Missing");
        var direct = NewMenu(Guid.NewGuid(), path: "/three", orderNo: 3, permissionName: "Explicit");
        var disabled = NewMenu(Guid.NewGuid(), isEnabled: false, permissionName: "Indirect");
        var available = new Dictionary<string, string?>
        {
            ["Explicit"] = "Missing", ["Indirect"] = "Missing", ["Indirect.Edit"] = "Indirect",
            ["Missing.LooksSimilar"] = null
        };

        MenuDefinition[] pages = [Page("/one", "Missing"), Page("/two", "Missing")];
        var tree = MenuVisibilityCalculator.BuildRolePermissionTree([direct, second, disabled, first], available, pages);

        tree.Single().Id.ShouldBe(direct.Id);
        tree.Single().PermissionNames.ShouldBeEmpty();
        tree.Single().Visibility.RequiredPermissionName.ShouldBe("Explicit");

        available["Missing"] = null;
        tree = MenuVisibilityCalculator.BuildRolePermissionTree([first, second, direct], available, pages);
        tree.Where(menu => menu.Id != direct.Id).ShouldAllBe(menu => menu.PermissionNames.SequenceEqual(new[] { "Missing" }));
    }

    [Fact]
    public void Role_Usage_Follows_Actual_Page_And_Never_Opens_It()
    {
        var users = NewMenu(Guid.NewGuid(), path: "/people/?tab=all", permissionName: "Users");
        var copy = NewMenu(Guid.NewGuid(), path: "/people#profile", permissionName: "Users");
        var repurposed = NewMenu(Guid.NewGuid(), path: "/unrelated", permissionName: "Users");
        repurposed.SetTemplate("identity-users", 5, false);
        var menus = new[] { users, copy, repurposed };
        var available = new Dictionary<string, string?>
        {
            ["Users"] = null, ["Edit"] = "Users", ["Export"] = null,
            ["Api"] = "Users", ["Unadvertised"] = "Export"
        };
        var described = new HashSet<string> { "Export", "Api" };
        RolePermissionPageBinding[] usage = [new("Export", "/people"), new("Unavailable", "/people")];

        MenuDefinition[] definitions = [Page("/people", "Users")];
        var tree = MenuVisibilityCalculator.BuildRolePermissionTree(menus, available, definitions, usage, described);

        tree.Count.ShouldBe(3);
        foreach (var page in tree.Where(item => item.Id != repurposed.Id))
            page.PermissionNames.ShouldBe(["Users", "Edit", "Export"]);
        tree.Single(item => item.Id == repurposed.Id).PermissionNames.ShouldBeEmpty();
        var afterHide = MenuVisibilityCalculator.BuildRolePermissionTree([repurposed], available, definitions, usage, described);
        afterHide.Single().PermissionNames.ShouldBeEmpty();
        afterHide.Single().Visibility.RequiredPermissionName.ShouldBe("Users");
        MenuVisibilityCalculator.Build(menus, new HashSet<string> { "Export" }).ShouldBeEmpty();
    }

    private static MenuDefinition Page(string path, string permission) =>
        new(path, null, MenuTypeEnum.Menu, path, null, path, null, 0, permission);
}
