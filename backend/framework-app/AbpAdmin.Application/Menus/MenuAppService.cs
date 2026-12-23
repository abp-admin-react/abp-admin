using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using AbpAdmin.OperationLogs;

namespace AbpAdmin.Menus;

/// <summary>宿主管理全局菜单模板，租户管理自己的菜单树。</summary>
[Authorize(AbpAdminPermissions.Menus.Default)]
public class MenuAppService : AbpAdminAppService, IMenuAppService
{
    private readonly IMenuTreeWriteLock _treeLock;
    private readonly IRepository<Menu, Guid> _menuRepository;
    private readonly IPermissionDefinitionManager _permissionDefinitionManager;
    private readonly IStringLocalizerFactory _stringLocalizerFactory;

    public MenuAppService(
        IMenuTreeWriteLock treeLock,
        IRepository<Menu, Guid> menuRepository,
        IPermissionDefinitionManager permissionDefinitionManager,
        IStringLocalizerFactory stringLocalizerFactory)
    {
        _treeLock = treeLock;
        _menuRepository = menuRepository;
        _permissionDefinitionManager = permissionDefinitionManager;
        _stringLocalizerFactory = stringLocalizerFactory;
    }

    public virtual async Task<ListResultDto<MenuTreeDto>> GetTreeAsync()
    {
        var menus = await _menuRepository.GetListAsync();
        if (menus.Count == 0) return new ListResultDto<MenuTreeDto>([]);
        return new ListResultDto<MenuTreeDto>(MenuTreeBuilder.Build(menus, await GetPagePermissionsAsync()));
    }

    private async Task<ILookup<string, string>> GetPagePermissionsAsync()
    {
        var contributors = LazyServiceProvider.LazyGetRequiredService<IEnumerable<IRolePermissionUsageContributor>>();
        var usages = contributors.SelectMany(c => c.GetUsages()).ToArray();
        var side = CurrentTenant.Id.HasValue ? MultiTenancySides.Tenant : MultiTenancySides.Host;
        var available = PagePermissionCatalog.RoleDefinitions(
            await _permissionDefinitionManager.GetPermissionsAsync(), side);
        return PagePermissionCatalog.Build(available,
            LazyServiceProvider.LazyGetRequiredService<MenuManager>().GetPageDefinitions(),
            PagePermissionCatalog.Bindings(contributors, usages), usages.Select(u => u.Name).ToHashSet(StringComparer.Ordinal)).Buttons;
    }

    public virtual async Task<MenuDto> GetAsync(Guid id)
    {
        var menu = await GetMenuAsync(id);
        return ObjectMapper.Map<Menu, MenuDto>(menu);
    }

    [Authorize(AbpAdminPermissions.Menus.Create)]
    [UnitOfWork(isTransactional: true)]
    [OperationLog("菜单管理", "创建菜单", BizNo = "{{_ret.id}}", Success = "创建了菜单「{{input.title}}」")]
    public virtual async Task<MenuDto> CreateAsync(MenuCreateDto input)
    {
        await _treeLock.AcquireAsync();
        await ValidateInputAsync(input);

        var menu = new Menu(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.ParentId,
            input.Type,
            input.Title,
            input.Name,
            input.Path,
            input.Icon,
            input.OrderNo,
            input.IsHide,
            input.IsEnabled,
            input.PermissionName)
        {
            Remark = input.Remark
        };

        await _menuRepository.InsertAsync(menu, autoSave: true);
        return ObjectMapper.Map<Menu, MenuDto>(menu);
    }

    [Authorize(AbpAdminPermissions.Menus.Update)]
    [UnitOfWork(isTransactional: true)]
    [OperationLog("菜单管理", "更新菜单", BizNo = "{{id}}", Success = "更新了菜单「{{input.title}}」")]
    public virtual async Task<MenuDto> UpdateAsync(Guid id, MenuUpdateDto input)
    {
        await _treeLock.AcquireAsync();
        var menu = await GetMenuAsync(id);

        if (!string.IsNullOrEmpty(input.ConcurrencyStamp)
            && menu.ConcurrencyStamp != input.ConcurrencyStamp)
        {
            throw new AbpDbConcurrencyException($"Menu '{id}' was modified by another user.");
        }

        if (input.ParentId == id)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuParentCycle);
        }

        await ValidateInputAsync(input, menu);

        menu.SetParent(input.ParentId);
        menu.SetType(input.Type);
        menu.SetTitle(input.Title);
        menu.SetName(input.Name);
        menu.SetPath(input.Path);
        menu.SetIcon(input.Icon);
        menu.SetOrderNo(input.OrderNo);
        menu.SetPermissionName(input.PermissionName);
        menu.Remark = input.Remark;
        menu.SetVisible(!input.IsHide);
        menu.SetEnabled(input.IsEnabled);

        await _menuRepository.UpdateAsync(menu, autoSave: true);
        return ObjectMapper.Map<Menu, MenuDto>(menu);
    }

    [Authorize(AbpAdminPermissions.Menus.Update)]
    [UnitOfWork(isTransactional: true)]
    [OperationLog("菜单管理", "配置按钮", BizNo = "{{id}}", Success = "更新了菜单「{{menu(id)}}」的按钮")]
    public virtual async Task UpdateButtonsAsync(Guid id, MenuButtonsUpdateDto input)
    {
        var menu = await GetMenuAsync(id);
        if (string.IsNullOrWhiteSpace(input.ConcurrencyStamp) || input.ConcurrencyStamp != menu.ConcurrencyStamp)
            throw new AbpDbConcurrencyException($"Menu '{id}' was modified by another user.");
        if (menu.Type != MenuTypeEnum.Menu || string.IsNullOrWhiteSpace(menu.Path))
            throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuInvalidButtons);

        var ordered = input.PermissionNames;
        if (ordered != null)
        {
            var catalog = await GetPagePermissionsAsync();
            var defaults = catalog[MenuTemplateDefinition.MenuRoute(menu.Path)];
            var allowed = defaults.ToHashSet(StringComparer.Ordinal);
            if (ordered.Any(name => !allowed.Remove(name)))
                throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuInvalidButtons);
            if (ordered.Length > 0 && ordered.SequenceEqual(defaults, StringComparer.Ordinal)) ordered = null;
        }

        menu.SetButtonNames(ordered);
        await _menuRepository.UpdateAsync(menu, autoSave: true);
    }

    [Authorize(AbpAdminPermissions.Menus.Delete)]
    [UnitOfWork(isTransactional: true)]
    [OperationLog("菜单管理", "删除菜单", BizNo = "{{id}}", Success = "删除了菜单「{{menu(id)}}」")]
    public virtual async Task DeleteAsync(Guid id)
    {
        await _treeLock.AcquireAsync();
        var menu = await GetMenuAsync(id);

        var childCount = await _menuRepository.CountAsync(x => x.ParentId == id);
        if (childCount > 0)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuHasChildren);
        }

        await _menuRepository.HardDeleteAsync(menu);
    }

    public virtual async Task<ListResultDto<PermissionOptionDto>> GetPermissionOptionsAsync()
    {
        var definitions = await _permissionDefinitionManager.GetPermissionsAsync();

        var options = new List<PermissionOptionDto>();
        foreach (var definition in definitions)
        {
            if (CurrentTenant.Id != null && definition.MultiTenancySide == MultiTenancySides.Host)
            {
                continue;
            }

            options.Add(new PermissionOptionDto
            {
                Name = definition.Name,
                DisplayName = LocalizePermissionName(definition),
                ParentName = definition.Parent?.Name
            });
        }

        return new ListResultDto<PermissionOptionDto>(options);
    }

    private string LocalizePermissionName(PermissionDefinition definition)
    {
        if (definition.DisplayName is not LocalizableString localizable)
        {
            return definition.Name;
        }

        try
        {
            var localized = localizable.Localize(_stringLocalizerFactory);
            return localized != null && !localized.ResourceNotFound ? localized.Value : definition.Name;
        }
        catch
        {
            return definition.Name;
        }
    }

    private async Task<Menu> GetMenuAsync(Guid id)
    {
        var menu = await _menuRepository.FindAsync(id);
        if (menu == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuNotFound).WithData("Id", id);
        }

        return menu;
    }

    private async Task ValidateInputAsync(MenuCreateDto input, Menu? original = null)
    {
        var (parentId, type, path, permissionName) = (input.ParentId, input.Type, input.Path, input.PermissionName);
        var excludeId = original?.Id;
        if (type is not (MenuTypeEnum.Catalog or MenuTypeEnum.Menu) ||
            (type == MenuTypeEnum.Menu && string.IsNullOrWhiteSpace(path)))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuTypeMismatch);
        }

        if (type == MenuTypeEnum.Menu && original?.Type == MenuTypeEnum.Catalog &&
            await _menuRepository.AnyAsync(x => x.ParentId == original.Id))
            throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuHasChildren);

        if (!string.IsNullOrWhiteSpace(path))
        {
            if (!path.StartsWith("/", StringComparison.Ordinal)
                || path.StartsWith("//", StringComparison.Ordinal)
                || path.Contains("://", StringComparison.Ordinal))
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuInvalidPath)
                    .WithData("Path", path);
            }

            var duplicate = await _menuRepository.FindAsync(x => x.Path == path && x.Id != excludeId);
            if (duplicate != null)
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuDuplicatePath)
                    .WithData("Path", path);
            }
        }

        if (parentId != original?.ParentId && parentId.HasValue)
            await CheckPlacementAsync(original?.Id, parentId.Value);

        if (!string.IsNullOrWhiteSpace(permissionName))
        {
            var definition = await _permissionDefinitionManager.GetOrNullAsync(permissionName);
            if (definition == null
                || (CurrentTenant.Id != null && definition.MultiTenancySide == MultiTenancySides.Host))
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuInvalidPermission)
                    .WithData("PermissionName", permissionName);
            }
        }
    }

    private async Task CheckPlacementAsync(Guid? id, Guid parentId)
    {
        var query = await _menuRepository.GetQueryableAsync();
        var rows = await AsyncExecuter.ToListAsync(query.Select(x => new { x.Id, x.ParentId, x.Type }));
        var nodes = rows.ToDictionary(x => x.Id);
        if (!nodes.TryGetValue(parentId, out var parent))
            throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuNotFound).WithData("Id", parentId);
        if (parent.Type != MenuTypeEnum.Catalog)
            throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuInvalidParent);

        var ancestors = new HashSet<Guid>();
        for (Guid? cursor = parentId; cursor is Guid key;)
        {
            if (key == id || !ancestors.Add(key))
                throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuParentCycle);
            if (!nodes.TryGetValue(key, out var node) || ancestors.Count >= MenuConsts.MaxTreeDepth)
                throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuInvalidParent);
            cursor = node.ParentId;
        }
        if (!id.HasValue) return;

        var children = rows.ToLookup(x => x.ParentId);
        var pending = new Queue<(Guid Id, int Depth)>();
        pending.Enqueue((id.Value, ancestors.Count + 1));
        while (pending.TryDequeue(out var current))
        {
            foreach (var child in children[current.Id])
            {
                if (current.Depth >= MenuConsts.MaxTreeDepth)
                    throw new BusinessException(AbpAdminDomainErrorCodes.Menus.MenuInvalidParent);
                pending.Enqueue((child.Id, current.Depth + 1));
            }
        }
    }
}
