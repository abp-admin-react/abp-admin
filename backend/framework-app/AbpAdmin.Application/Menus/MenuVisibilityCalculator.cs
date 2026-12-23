using System;
using System.Collections.Generic;
using System.Linq;
using AbpAdmin.Identity;

namespace AbpAdmin.Menus;

public static class MenuVisibilityCalculator
{
    private static readonly Guid RootKey = Guid.Empty;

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

    public static List<RolePermissionMenuItemDto> BuildRolePermissionTree(
        IReadOnlyCollection<Menu> menus, IReadOnlyDictionary<string, string?> availablePermissions,
        IReadOnlyCollection<MenuDefinition> pageDefinitions, IEnumerable<RolePermissionPageBinding>? pageBindings = null,
        IReadOnlySet<string>? describedPermissions = null)
    {
        var permissions = PagePermissionCatalog.Build(availablePermissions, pageDefinitions, pageBindings, describedPermissions);
        var pages = new List<RolePermissionMenuItemDto>();
        var tree = BuildTree<RolePermissionMenuItemDto>(menus, static _ => true, (menu, children) =>
        {
            var anyPermissions = menu.GetAnyPermissionNames();
            var node = new RolePermissionMenuItemDto
            {
                Id = menu.Id,
                Title = menu.Title,
                IsCustomTitle = MenuTemplateDefinition.UsesCustomTitle(menu),
                TemplateKey = menu.GetTemplateKey(),
                Name = menu.Name,
                Path = menu.Path,
                Icon = menu.Icon,
                PermissionNames = menu.Type == MenuTypeEnum.Menu
                    ? PagePermissionCatalog.OrderedButtons(menu, permissions.Buttons[MenuTemplateDefinition.MenuRoute(menu.Path)].ToArray())
                    : [],
                Visibility = DescribeVisibility(menu, anyPermissions, availablePermissions),
                Children = children
            };
            if (node.PermissionNames.Length > 0) pages.Add(node);
            else if (children.Count == 0 && node.Visibility.RequiredPermissionName == null &&
                     node.Visibility.AnyPermissionNames.Length == 0) return null;
            return node;
        });
        permissions.AssignPrimaryButtons(pages);
        return tree;
    }

    private static RoleMenuVisibilityDto DescribeVisibility(Menu menu, string[] anyPermissions,
        IReadOnlyDictionary<string, string?> available)
    {
        var required = menu.PermissionName is { } name && available.ContainsKey(name) ? name : null;
        var any = anyPermissions.Where(available.ContainsKey).ToArray();
        return new RoleMenuVisibilityDto
        {
            RequiredPermissionName = required,
            AnyPermissionNames = any.Distinct(StringComparer.Ordinal).ToArray(),
            HasOtherConditions = required != menu.PermissionName || any.Length != anyPermissions.Length ||
                IsFinanceReconciliation(menu) || (menu.TenantId != null && IsFinanceOverview(menu))
        };
    }

    internal static bool IsFinanceReconciliation(Menu menu) => menu.GetTemplateKey() == "finance-reconcile" &&
        string.Equals(MenuTemplateDefinition.MenuRoute(menu.Path), "/finance/reconcile", StringComparison.OrdinalIgnoreCase);

    internal static bool IsFinanceOverview(Menu menu) => menu.GetTemplateKey() == "finance-overview" &&
        string.Equals(MenuTemplateDefinition.MenuRoute(menu.Path), "/finance/overview", StringComparison.OrdinalIgnoreCase);

    private static List<T> BuildTree<T>(
        IReadOnlyCollection<Menu> menus, Func<Menu, bool> include, Func<Menu, List<T>, T?> project) where T : class
    {
        var byId = menus.ToDictionary(x => x.Id);
        var visibleIds = ComputeVisibleIds(menus, byId, include);
        var children = BuildChildrenMap(menus, byId, visibleIds);
        return Assemble(RootKey, children, project);
    }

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
