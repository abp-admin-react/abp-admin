using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Authorization.Permissions;

namespace AbpAdmin.Menus;

/// <summary>获取当前登录用户可见的菜单。</summary>
[Authorize]
public class MyMenuAppService : AbpAdminAppService, IMyMenuAppService
{
    private readonly MenuManager _menuManager;
    private readonly IPermissionChecker _permissionChecker;

    public MyMenuAppService(
        MenuManager menuManager,
        IPermissionChecker permissionChecker)
    {
        _menuManager = menuManager;
        _permissionChecker = permissionChecker;
    }

    public virtual async Task<ListResultDto<MyMenuItemDto>> GetAsync()
    {
        if (CurrentTenant.Id is { } tenantId)
        {
            await _menuManager.EnsureTenantMenusAsync(tenantId);
        }

        var menus = await _menuManager.GetNavigationMenusAsync();
        if (menus.Count == 0)
        {
            return new ListResultDto<MyMenuItemDto>(new List<MyMenuItemDto>());
        }

        var grantedPermissions = await GetGrantedPermissionsAsync(menus);
        menus.RemoveAll(menu =>
            MenuVisibilityCalculator.IsFinanceReconciliation(menu)
                ? grantedPermissions.Contains("Finance.Scope.Agent") && !grantedPermissions.Contains("Finance.Scope.All")
                : CurrentTenant.Id != null && MenuVisibilityCalculator.IsFinanceOverview(menu) &&
                  !menu.GetAnyPermissionNames().Append(menu.PermissionName).Any(permission =>
                      permission != null && permission != "SettingUi.ShowSettingPage" && grantedPermissions.Contains(permission)));
        var roots = MenuVisibilityCalculator.Build(menus, grantedPermissions);
        return new ListResultDto<MyMenuItemDto>(roots);
    }

    private async Task<HashSet<string>> GetGrantedPermissionsAsync(IReadOnlyCollection<Menu> menus)
    {
        var permissionNames = menus
            .SelectMany(menu => menu.PermissionName == null
                ? menu.GetAnyPermissionNames()
                : menu.GetAnyPermissionNames().Append(menu.PermissionName))
            .Concat(menus.Any(MenuVisibilityCalculator.IsFinanceReconciliation)
                ? new[] { "Finance.Scope.Agent", "Finance.Scope.All" }
                : Array.Empty<string>())
            .Distinct()
            .ToArray();
        if (permissionNames.Length == 0)
        {
            return new HashSet<string>();
        }

        var batchResult = await _permissionChecker.IsGrantedAsync(permissionNames);
        return batchResult.Result
            .Where(x => x.Value == PermissionGrantResult.Granted)
            .Select(x => x.Key)
            .ToHashSet();
    }
}
