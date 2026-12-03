using System;
using System.Collections.Generic;
using System.Linq;
using AbpAdmin.Identity;

namespace AbpAdmin.Menus;

/// <summary>
/// 组装用户侧栏和角色授权的导航树。两者复用排序、隐藏上浮、停用剔除及空目录折叠规则。
/// </summary>
public static class MenuVisibilityCalculator
{
    /// <summary>根级挂载键（避免可空 Guid 的字典键）。</summary>
    private static readonly Guid RootKey = Guid.Empty;

    /// <summary>
    /// 计算并组装当前用户可见的菜单树。
    /// </summary>
    public static List<MyMenuItemDto> Build(
        IReadOnlyCollection<Menu> menus,
        ISet<string> grantedPermissions)
    {
        bool ConstraintPassed(Menu menu)
        {
            var anyPermissions = menu.GetAnyPermissionNames();
            return (menu.PermissionName == null || grantedPermissions.Contains(menu.PermissionName)) &&
                   (anyPermissions.Length == 0 || anyPermissions.Any(grantedPermissions.Contains));
        }

        return BuildTree<MyMenuItemDto>(menus, ConstraintPassed, (menu, children) => new MyMenuItemDto
        {
            Title = menu.Title,
            IsCustomTitle = MenuTemplateDefinition.UsesCustomTitle(menu),
            TemplateKey = menu.GetTemplateKey(),
            Name = menu.Name,
            Path = menu.Path,
            Icon = menu.Icon,
            Children = children
        });
    }

    /// <summary>仅投影 ABP 本次返回的权限。模块声明优先，普通子操作可沿 ABP 父链复用菜单入口。</summary>
    public static List<RolePermissionMenuItemDto> BuildRolePermissionTree(
        IReadOnlyCollection<Menu> menus, IReadOnlyDictionary<string, string?> availablePermissions,
        IReadOnlyCollection<MenuDefinition> pageDefinitions, IEnumerable<RolePermissionPageBinding>? pageBindings = null,
        IReadOnlySet<string>? describedPermissions = null)
    {
        var pageNames = (pageBindings ?? []).SelectMany(binding => binding.PagePaths
            .Select(path => (Path: MenuRoute(path), binding.PermissionName)))
            .ToLookup(item => item.Path, item => item.PermissionName, StringComparer.OrdinalIgnoreCase);
        var defaultGuards = pageDefinitions.Where(page => page.Type == MenuTypeEnum.Menu && page.Path != null)
            .SelectMany(page => (page.AnyPermissionNames ?? []).Prepend(page.PermissionName).OfType<string>()
                .Select(name => (Path: MenuRoute(page.Path), Name: name)))
            .ToLookup(item => item.Path, item => item.Name, StringComparer.OrdinalIgnoreCase);
        var direct = new Dictionary<string, List<Guid>>(StringComparer.Ordinal);
        var entries = new Dictionary<string, List<Guid>>(StringComparer.Ordinal);
        var assigned = new Dictionary<Guid, List<string>>();
        var catalogIds = new HashSet<Guid>();

        static void Bind(Dictionary<string, List<Guid>> index, string name, Guid menuId)
        {
            if (!index.TryGetValue(name, out var ids)) index[name] = ids = [];
            ids.Add(menuId);
        }

        var tree = BuildTree<RolePermissionMenuItemDto>(menus, static _ => true, (menu, children) =>
        {
            var guards = menu.GetAnyPermissionNames().Prepend(menu.PermissionName).OfType<string>()
                .Where(name => describedPermissions?.Contains(name) != true).Distinct(StringComparer.Ordinal).ToArray();
            var pagePath = MenuRoute(menu.Path);
            // 编辑过的导航条件仍控制入口。子操作只跟随实际页面，不能被旧模板 Key 或自定义门槛带走。
            var pageGuards = defaultGuards[pagePath]
                .Where(name => describedPermissions?.Contains(name) != true).Distinct(StringComparer.Ordinal).ToArray();
            foreach (var name in pageGuards)
                Bind(entries, name, menu.Id);
            foreach (var name in guards.Concat(pageGuards).Concat(pageNames[pagePath]).Distinct(StringComparer.Ordinal))
                Bind(direct, name, menu.Id);
            if (menu.Type == MenuTypeEnum.Catalog) catalogIds.Add(menu.Id);
            return new RolePermissionMenuItemDto
            {
                Id = menu.Id, Title = menu.Title, IsCustomTitle = MenuTemplateDefinition.UsesCustomTitle(menu),
                TemplateKey = menu.GetTemplateKey(), Name = menu.Name, Path = menu.Path, Icon = menu.Icon,
                Children = children
            };
        });

        foreach (var (name, parentName) in availablePermissions)
        {
            IEnumerable<Guid>? locations = null;
            if (direct.TryGetValue(name, out var exact))
            {
                locations = exact;
            }
            else if (describedPermissions?.Contains(name) != true)
            {
                // 仅继承菜单入口；另一操作的展示位置不能证明其子权限也在同一页面生效。
                var seen = new HashSet<string>(StringComparer.Ordinal) { name };
                var parent = parentName;
                while (parent != null && seen.Add(parent) && describedPermissions?.Contains(parent) != true)
                {
                    if (entries.TryGetValue(parent, out var inherited))
                    {
                        locations = availablePermissions.ContainsKey(parent) ? inherited : inherited.Take(1);
                        break;
                    }
                    availablePermissions.TryGetValue(parent, out parent);
                }
            }

            if (locations == null) continue;
            foreach (var id in locations)
            {
                if (!assigned.TryGetValue(id, out var names)) assigned[id] = names = [];
                names.Add(name);
            }
        }

        bool Prune(RolePermissionMenuItemDto node)
        {
            node.Children.RemoveAll(Prune);
            node.PermissionNames = assigned.TryGetValue(node.Id, out var names) ? names.ToArray() : [];
            return node.Children.Count == 0 && (node.PermissionNames.Length == 0 || catalogIds.Contains(node.Id));
        }
        tree.RemoveAll(Prune);
        return tree;
    }

    internal static string MenuRoute(string? path)
    {
        if (string.IsNullOrEmpty(path)) return string.Empty;
        var suffix = path.IndexOfAny(['?', '#']);
        return (suffix < 0 ? path : path[..suffix]).TrimEnd('/');
    }

    private static List<T> BuildTree<T>(
        IReadOnlyCollection<Menu> menus, Func<Menu, bool> include, Func<Menu, List<T>, T?> project) where T : class
    {
        return Assemble(RootKey, GetChildrenByParent(menus, include), project);
    }

    private static Dictionary<Guid, List<Menu>> GetChildrenByParent(IReadOnlyCollection<Menu> menus, Func<Menu, bool> include)
    {
        var byId = menus.ToDictionary(x => x.Id);
        var visibleIds = ComputeVisibleIds(menus, byId, include);
        return BuildChildrenMap(menus, byId, visibleIds);
    }

    /// <summary>
    /// 可见节点 Id 集：自身启用 + 祖先链完整且全部启用 + ABP 权限约束通过。
    /// 祖先链断链（ParentId 指向不存在的节点）时该节点不可见。
    /// </summary>
    internal static HashSet<Guid> ComputeVisibleIds(
        IReadOnlyCollection<Menu> menus,
        IReadOnlyDictionary<Guid, Menu> byId,
        Func<Menu, bool> constraintPassed)
    {
        var visibleIds = new HashSet<Guid>();
        foreach (var menu in menus.Where(x => x.IsEnabled))
        {
            var chain = MenuTreeWalker.AncestorChainOf(byId, menu.Id);
            if (chain != null && chain.All(a => a.IsEnabled) && constraintPassed(menu))
            {
                visibleIds.Add(menu.Id);
            }
        }

        return visibleIds;
    }

    /// <summary>
    /// 按挂载父分组：每个「可见且未隐藏」的节点挂到最近的可见且未隐藏的祖先下，
    /// 中间的隐藏/被过滤祖先视作透明（子节点上浮），找不到则挂根级。
    /// </summary>
    internal static Dictionary<Guid, List<Menu>> BuildChildrenMap(
        IReadOnlyCollection<Menu> menus,
        IReadOnlyDictionary<Guid, Menu> byId,
        IReadOnlyCollection<Guid> visibleIds)
    {
        var childrenByParentId = new Dictionary<Guid, List<Menu>>();
        foreach (var menu in menus)
        {
            if (!visibleIds.Contains(menu.Id) || menu.IsHide)
            {
                continue;
            }

            var parentKey = ResolveAttachParent(byId, visibleIds, menu) ?? RootKey;
            if (!childrenByParentId.TryGetValue(parentKey, out var list))
            {
                childrenByParentId[parentKey] = list = new List<Menu>();
            }

            list.Add(menu);
        }

        return childrenByParentId;
    }

    /// <summary>组装 DTO 树：OrderNo 升序 + Title 序数；目录节点的子级全灭则整组折叠。</summary>
    private static List<T> Assemble<T>(Guid parentId, IReadOnlyDictionary<Guid, List<Menu>> childrenByParentId,
        Func<Menu, List<T>, T?> project) where T : class
    {
        var result = new List<T>();
        if (!childrenByParentId.TryGetValue(parentId, out var items))
        {
            return result;
        }
        foreach (var menu in items.OrderBy(x => x.OrderNo).ThenBy(x => x.Title, StringComparer.Ordinal))
        {
            var children = Assemble(menu.Id, childrenByParentId, project);
            if (menu.Type == MenuTypeEnum.Catalog && children.Count == 0)
            {
                continue;
            }

            if (project(menu, children) is { } item)
            {
                result.Add(item);
            }
        }

        return result;
    }

    /// <summary>沿祖先链向上找最近的「可见且未隐藏」祖先作为挂载父；断链或找不到返回 null（挂根级）。</summary>
    private static Guid? ResolveAttachParent(
        IReadOnlyDictionary<Guid, Menu> byId,
        IReadOnlyCollection<Guid> visibleIds,
        Menu menu)
    {
        var chain = MenuTreeWalker.AncestorChainOf(byId, menu.Id);
        if (chain == null)
        {
            return null;
        }

        foreach (var ancestor in chain)
        {
            if (visibleIds.Contains(ancestor.Id) && !ancestor.IsHide)
            {
                return ancestor.Id;
            }
        }

        return null;
    }
}
