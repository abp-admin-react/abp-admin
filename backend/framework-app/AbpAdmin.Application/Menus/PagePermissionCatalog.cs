using System;
using System.Collections.Generic;
using System.Linq;
using AbpAdmin.Identity;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Menus;

internal sealed class PagePermissionCatalog
{
    private readonly Dictionary<string, string[]> _routes;
    internal ILookup<string, string> Buttons { get; }

    private PagePermissionCatalog(Dictionary<string, string[]> routes)
    {
        _routes = routes;
        Buttons = routes.SelectMany(pair => pair.Value.Select(path => (Path: path, Name: pair.Key)))
            .ToLookup(item => item.Path, item => item.Name, StringComparer.OrdinalIgnoreCase);
    }

    internal void AssignPrimaryButtons(IReadOnlyList<RolePermissionMenuItemDto> pages)
    {
        var owners = new Dictionary<string, (int Route, int Variant, Guid Id)>(StringComparer.Ordinal);
        foreach (var page in pages)
        {
            var route = MenuTemplateDefinition.MenuRoute(page.Path);
            var variant = page.TemplateKey != null ? 0 :
                string.Equals(page.Path, route, StringComparison.OrdinalIgnoreCase) ? 1 : 2;
            foreach (var name in page.PermissionNames)
            {
                var index = Array.FindIndex(_routes[name], item => string.Equals(item, route, StringComparison.OrdinalIgnoreCase));
                var candidate = (index, variant, page.Id);
                if (!owners.TryGetValue(name, out var current) || candidate.CompareTo(current) < 0)
                    owners[name] = candidate;
            }
        }

        foreach (var page in pages)
            page.PrimaryPermissionNames = page.PermissionNames.Where(name => owners[name].Id == page.Id).ToArray();
    }

    internal static string[] OrderedButtons(Menu menu, string[] available) =>
        menu.GetButtonNames() is { } names
            ? names.Intersect(available, StringComparer.Ordinal).ToArray()
            : available;

    internal static Dictionary<string, string?> RoleDefinitions(
        IEnumerable<PermissionDefinition> definitions, MultiTenancySides side) =>
        definitions.Where(p => p.IsAvailableToRoles(side))
            .ToDictionary(p => p.Name, p => p.Parent?.Name, StringComparer.Ordinal);

    internal static RolePermissionPageBinding[] Bindings(
        IEnumerable<IRolePermissionUsageContributor> contributors, IEnumerable<RolePermissionUsage> usages) =>
        usages.Select(u => new RolePermissionPageBinding(u.Name, u.PagePaths))
            .Concat(contributors.SelectMany(c => c.GetPageBindings())).ToArray();

    internal static PagePermissionCatalog Build(
        IReadOnlyDictionary<string, string?> available, IReadOnlyCollection<MenuDefinition> pages,
        IEnumerable<RolePermissionPageBinding>? bindings, IReadOnlySet<string>? described)
    {
        var guards = pages.Where(page => page.Type == MenuTypeEnum.Menu && page.Path != null)
            .SelectMany(page => (page.AnyPermissionNames ?? []).Prepend(page.PermissionName).OfType<string>()
                .Select(name => (Name: name, Path: MenuTemplateDefinition.MenuRoute(page.Path))))
            .GroupBy(item => item.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                StringComparer.Ordinal);
        var declared = (bindings ?? []).ToLookup(item => item.PermissionName, StringComparer.Ordinal);
        IEnumerable<string> Paths(string name)
        {
            var routes = declared[name].SelectMany(item => item.PagePaths).Select(MenuTemplateDefinition.MenuRoute);
            if (described?.Contains(name) == true) return routes;
            if (guards.TryGetValue(name, out var own))
                return own.Length == 1 ? own.Concat(routes) : routes.Concat(own);
            if (declared.Contains(name)) return routes;

            var seen = new HashSet<string>(StringComparer.Ordinal) { name };
            while (available.TryGetValue(name, out var parent) && parent != null && seen.Add(parent))
            {
                if (described?.Contains(parent) == true) break;
                if (guards.TryGetValue(parent, out var candidates)) return candidates.Length == 1 ? candidates : [];
                name = parent;
            }
            return [];
        }

        return new PagePermissionCatalog(available.Keys.ToDictionary(name => name,
            name => Paths(name).Where(path => path.Length != 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            StringComparer.Ordinal));
    }
}
