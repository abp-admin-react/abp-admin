using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace AbpAdmin.Menus;

/* MenuVisibilityCalculator（my-menu 可见性算法）的纯函数单测：
 * 覆盖「隐藏上浮 / 停用剔除 / 空目录折叠 / ABP 权限绑定 / 断链 / 排序」矩阵。
 * 不依赖测试基建（纯静态类 + 内存构造实体），是对 MyMenuAppService.GetAsync 重构抽出的
 * 计算器的行为锚定；集成路径（含懒拷贝、真实权限检查器）由 MenuAppServiceTests 覆盖。
 */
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

        // 隐藏目录自身不出现；子页上浮到根级
        var paths = FlattenPaths(tree);
        paths.ShouldNotContain("/hidden");
        paths.ShouldContain("/hidden/child");
        tree.Any(x => x.Path == "/hidden/child").ShouldBeTrue();
    }

    [Fact]
    public void Hidden_Child_Bubbles_Up_To_Nearest_Visible_Ancestor()
    {
        // root(可见) > mid(隐藏) > leaf(可见)：leaf 应上浮挂到 root 下，而不是根级
        var root = NewMenu(Guid.NewGuid(), type: MenuTypeEnum.Catalog, path: "/root");
        var mid = NewMenu(Guid.NewGuid(), parentId: root.Id, type: MenuTypeEnum.Catalog, path: "/root/mid", isHide: true);
        var leaf = NewMenu(Guid.NewGuid(), parentId: mid.Id, path: "/root/mid/leaf");

        var tree = Build(new List<Menu> { root, mid, leaf });

        tree.Count.ShouldBe(1);
        tree[0].Path.ShouldBe("/root");
        tree[0].Children.Count.ShouldBe(1);
        tree[0].Children[0].Path.ShouldBe("/root/mid/leaf");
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
        // 目录的可见后代藏在更深的已过滤层级下时目录仍保留（不折叠）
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
        // ParentId 指向不存在的节点（悬空）→ 该节点不可见（保守语义）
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
        // 同 OrderNo 按 Title 序数比较："/b" < "/c"（路径作 Title 兜底场景）
        tree.Select(x => x.Path).ShouldBe(new[] { "/b", "/c", "/a" });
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
        catalog.Children.Select(child => child.Id).ShouldBe(new[] { page.Id, alternative.Id });
        var first = catalog.Children[0];
        first.Title.ShouldBe(page.Title);
        first.IsCustomTitle.ShouldBeTrue();
        first.TemplateKey.ShouldBe("receipts-contribution");
        first.Name.ShouldBe(page.Name);
        first.Path.ShouldBe(page.Path);
        first.Icon.ShouldBe(page.Icon);
        first.PermissionNames.ShouldBe(new[] { "View", "ViewTeam" });
        catalog.Children[1].PermissionNames.ShouldBe(new[] { "ViewTeam" });
        MenuVisibilityCalculator.BuildRolePermissionTree(menus, new Dictionary<string, string?>(), []).ShouldBeEmpty();
    }

    [Fact]
    public void Role_Navigation_Assigns_An_Unmapped_Child_Of_A_Missing_Parent_Once_After_Explicit_Bindings()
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

        tree.Select(menu => menu.Id).ShouldBe(new[] { first.Id, direct.Id });
        tree[0].PermissionNames.ShouldBe(new[] { "Indirect", "Indirect.Edit" });
        tree[1].PermissionNames.ShouldBe(new[] { "Explicit" });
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
        tree.Single(item => item.Id == repurposed.Id).PermissionNames.ShouldBe(["Users"]);
        var afterHide = MenuVisibilityCalculator.BuildRolePermissionTree([repurposed], available, definitions, usage, described);
        afterHide.Single().PermissionNames.ShouldBe(["Users"]);
        // The actual sidebar still checks its own configured guards.
        MenuVisibilityCalculator.Build(menus, new HashSet<string> { "Export" }).ShouldBeEmpty();
    }

    private static MenuDefinition Page(string path, string permission) =>
        new(path, null, MenuTypeEnum.Menu, path, null, path, null, 0, permission);
}
