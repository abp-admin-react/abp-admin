using System.Collections.Generic;
using System.Linq;
using AbpAdmin.Menus;

namespace AbpAdmin;

public static class MenuTreeBuilder
{
    public static List<MenuTreeDto> Build(IEnumerable<Menu> menus, ILookup<string, string>? pagePermissions = null)
    {
        var dtoById = menus.ToDictionary(
            x => x.Id,
            x =>
            {
                var available = x.Type == MenuTypeEnum.Menu && pagePermissions != null
                    ? pagePermissions[MenuTemplateDefinition.MenuRoute(x.Path)].ToArray() : null;
                return new MenuTreeDto
                {
                    Id = x.Id,
                    TenantId = x.TenantId,
                    ParentId = x.ParentId,
                    Type = x.Type,
                    Title = x.Title,
                    Name = x.Name,
                    Path = x.Path,
                    Icon = x.Icon,
                    OrderNo = x.OrderNo,
                    IsHide = x.IsHide,
                    IsEnabled = x.IsEnabled,
                    PermissionName = x.PermissionName,
                    AnyPermissionNames = x.AnyPermissionNames,
                    AvailableButtonNames = available,
                    PagePermissionNames = available == null ? [] : PagePermissionCatalog.OrderedButtons(x, available),
                    Remark = x.Remark,
                    ConcurrencyStamp = x.ConcurrencyStamp
                };
            });

        var roots = new List<MenuTreeDto>();
        foreach (var dto in dtoById.Values)
        {
            if (dto.ParentId != null && dtoById.TryGetValue(dto.ParentId.Value, out var parent))
            {
                parent.Children.Add(dto);
            }
            else
            {
                roots.Add(dto);
            }
        }

        Sort(roots);
        return roots;
    }

    public static void Sort(List<MenuTreeDto> nodes)
    {
        nodes.Sort((a, b) =>
            a.OrderNo != b.OrderNo
                ? a.OrderNo.CompareTo(b.OrderNo)
                : string.CompareOrdinal(a.Title, b.Title));
        foreach (var node in nodes)
        {
            Sort(node.Children);
        }
    }
}
