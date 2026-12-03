using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Menus;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SimpleStateChecking;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IRolePermissionAppService), typeof(IPermissionAppService), typeof(PermissionAppService))]
[RemoteService(false)]
public class RolePermissionAppService(
    IRolePermissionTarget target,
    MenuManager menuManager,
    IEnumerable<IRolePermissionUsageContributor> usageContributors,
    IPermissionManager permissionManager,
    IPermissionChecker permissionChecker,
    IPermissionDefinitionManager permissionDefinitionManager,
    IResourcePermissionManager resourcePermissionManager,
    IResourcePermissionGrantRepository resourcePermissionGrantRepository,
    IOptions<PermissionManagementOptions> options,
    ISimpleStateCheckerManager<PermissionDefinition> simpleStateCheckerManager)
    : PermissionAppService(permissionManager, permissionChecker, permissionDefinitionManager, resourcePermissionManager,
        resourcePermissionGrantRepository, options, simpleStateCheckerManager), IRolePermissionAppService
{
    [Authorize(IdentityPermissions.Roles.ManagePermissions)]
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<RolePermissionListResultDto> GetAsync(Guid id, string expectedRoleName)
    {
        var name = await target.LockAsync(id, expectedRoleName, forUpdate: false);
        var permissions = await base.GetAsync(RolePermissionValueProvider.ProviderName, name);
        var result = new RolePermissionListResultDto
        {
            EntityDisplayName = permissions.EntityDisplayName,
            Groups = permissions.Groups
        };
        var available = permissions.Groups.SelectMany(group => group.Permissions)
            .ToDictionary(permission => permission.Name, permission => (string?)permission.ParentName, StringComparer.Ordinal);
        if (available.Count > 0)
        {
            // ABP 已按宿租、提供方及启用状态筛选；说明不能把被过滤的权限带回响应。
            var usages = usageContributors.SelectMany(c => c.GetUsages())
                .Where(usage => available.ContainsKey(usage.Name)).ToDictionary(usage => usage.Name, StringComparer.Ordinal);
            result.PermissionUsages = usages.Values.Select(usage => new RolePermissionUsageDto
            {
                Name = usage.Name, Section = usage.Section, Description = usage.Description,
                IndividualOnly = usage.IndividualOnly
            }).ToList();
            // 菜单只用于展示授权位置。尚未配置导航的租户仍可读取 ABP 权限。
            var menus = await menuManager.GetNavigationMenusAsync();
            if (menus.Count > 0)
            {
                var pageBindings = usages.Values.Select(u => new RolePermissionPageBinding(u.Name, u.PagePaths))
                    .Concat(usageContributors.SelectMany(c => c.GetPageBindings())
                        .Where(binding => available.ContainsKey(binding.PermissionName))).ToArray();
                result.MenuTree = MenuVisibilityCalculator.BuildRolePermissionTree(
                    menus, available, menuManager.GetPageDefinitions(), pageBindings, usages.Keys.ToHashSet(StringComparer.Ordinal));
            }
        }
        return result;
    }

    [Authorize(IdentityPermissions.Roles.ManagePermissions)]
    [UnitOfWork(isTransactional: true)]
    public virtual async Task UpdateAsync(Guid id, UpdateRolePermissionsDto input)
    {
        var name = await target.LockAsync(id, input.ExpectedRoleName, forUpdate: true);
        // Preserve ABP's provider policy, operator permission filtering, events and cache invalidation.
        await base.UpdateAsync(RolePermissionValueProvider.ProviderName, name, new UpdatePermissionsDto { Permissions = input.Permissions });
    }

    public override async Task UpdateAsync(string providerName, string providerKey, UpdatePermissionsDto input)
    {
        if (providerName == RolePermissionValueProvider.ProviderName)
        {
            await CheckProviderPolicy(providerName);
            throw new BusinessException(AbpAdminDomainErrorCodes.Identity.RolePermissionIdRequired);
        }

        await base.UpdateAsync(providerName, providerKey, input);
    }
}
