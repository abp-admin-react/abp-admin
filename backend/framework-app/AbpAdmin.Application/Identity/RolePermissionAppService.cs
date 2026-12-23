using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Menus;
using AbpAdmin.DataScopes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.PermissionManagement;
using Volo.Abp.PermissionManagement.Identity;
using Volo.Abp.SimpleStateChecking;
using Volo.Abp.Uow;
using Volo.Abp.Validation;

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
    protected override async Task<GetPermissionListResultDto> GetInternalAsync(
        string? groupName, string providerName, string providerKey)
    {
        if (providerName == UserPermissionValueProvider.ProviderName)
        {
            if (!Guid.TryParse(providerKey, out var id)) throw new AbpAuthorizationException();
            await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>().EnsureVisibleAsync(id, EmployeeDirectoryPermissions.ManagePermissions);
            providerKey = id.ToString();
        }
        var result = await base.GetInternalAsync(groupName, providerName, providerKey);
        if (providerName == RolePermissionValueProvider.ProviderName &&
            OrganizationUnitRoleConferralGuard.IsAdminRole(providerKey))
        {
            foreach (var permission in result.Groups.SelectMany(group => group.Permissions))
                permission.IsEditable = false;
        }
        return result;
    }

    [Authorize(IdentityPermissions.Roles.ManagePermissions)]
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<RolePermissionListResultDto> GetAsync(Guid id, string expectedRoleName)
    {
        var role = await target.LockAsync(id, expectedRoleName, forUpdate: false);
        var permissions = await base.GetAsync(RolePermissionValueProvider.ProviderName, role.Name);
        var result = new RolePermissionListResultDto
        {
            EntityDisplayName = permissions.EntityDisplayName,
            IsDefault = role.IsDefault,
            Groups = permissions.Groups
        };
        var available = permissions.Groups.SelectMany(group => group.Permissions)
            .ToDictionary(permission => permission.Name, permission => (string?)permission.ParentName, StringComparer.Ordinal);
        if (available.Count > 0)
        {
            var usages = usageContributors.SelectMany(c => c.GetUsages())
                .Where(usage => available.ContainsKey(usage.Name)).ToDictionary(usage => usage.Name, StringComparer.Ordinal);
            result.PermissionUsages = usages.Values.Select(usage => new RolePermissionUsageDto
            {
                Name = usage.Name, Section = usage.Section, Description = usage.Description,
                IndividualOnly = usage.IndividualOnly
            }).ToList();
            var menus = await menuManager.GetNavigationMenusAsync();
            if (menus.Count > 0)
            {
                var pageBindings = PagePermissionCatalog.Bindings(usageContributors, usages.Values);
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
        var role = await target.LockAsync(id, input.ExpectedRoleName, forUpdate: true);
        OrganizationUnitRoleConferralGuard.EnsureNotAdminRole(role.Name);
        if (input.ExpectedIsDefault is { } expectedDefault && expectedDefault != role.IsDefault)
            throw new AbpDbConcurrencyException("Default role assignment changed before the edit was saved.");
        var changes = new Dictionary<string, bool>();
        foreach (var item in input.Permissions)
            if (item == null || string.IsNullOrWhiteSpace(item.Name) || !changes.TryAdd(item.Name, item.IsGranted))
                throw new AbpValidationException("授权变更不可包含空白或重复的权限名。");
        if (input.ExpectedPermissions is { } expected)
            await VerifyChangesAsync(role.Name, changes, expected);

        var limits = await LazyServiceProvider.LazyGetRequiredService<ICurrentDataScopeProvider>()
            .GetEmployeeGrantLimitsAsync(role.Name, changes);
        if (limits.Any(limit => !limit.IsAll))
        {
            var ranges = LazyServiceProvider.LazyGetRequiredService<IRepository<RoleDataScope, Guid>>();
            var range = await AsyncExecuter.FirstOrDefaultAsync((await ranges.WithDetailsAsync(x => x.CustomOrganizationUnits))
                .Where(x => x.TenantId == CurrentTenant.Id && x.RoleName == role.Name && x.Purpose == DataScopePurposeEnum.Employees));
            if (range != null)
                foreach (var limit in limits)
                    limit.EnsureCanGrant(range.ScopeType, range.CustomOrganizationUnits.Select(ou => ou.OrganizationUnitId));
        }

        await base.UpdateAsync(RolePermissionValueProvider.ProviderName, role.Name, new UpdatePermissionsDto { Permissions = input.Permissions });
    }

    private async Task VerifyChangesAsync(string name, IReadOnlyDictionary<string, bool> changes, UpdatePermissionDto[] expected)
    {
        const string invalid = "授权变更和原状态必须逐项匹配，权限名不可重复。";
        var before = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var item in expected)
            if (item == null || string.IsNullOrWhiteSpace(item.Name) || !before.TryAdd(item.Name, item.IsGranted))
                throw new AbpValidationException(invalid);
        foreach (var (permission, updated) in changes)
            if (!before.TryGetValue(permission, out var granted) || granted == updated)
                throw new AbpValidationException(invalid);
        if (before.Count != changes.Count)
            throw new AbpValidationException(invalid);

        var snapshot = await base.GetAsync(RolePermissionValueProvider.ProviderName, name);
        var current = snapshot.Groups.SelectMany(group => group.Permissions)
            .ToDictionary(permission => permission.Name, StringComparer.Ordinal);
        foreach (var (permission, wasGranted) in before)
        {
            if (!current.TryGetValue(permission, out var actual) || !actual.IsEditable)
                throw new AbpAuthorizationException();
            if (actual.IsGranted != wasGranted)
                throw new AbpDbConcurrencyException("The role permission changed before the edit was saved.");
        }
    }

    /// <summary>仅更新明确提交的个人授权差量。旧客户端提交的是所有来源的并集，不能当作个人授权。</summary>
    [Authorize(IdentityPermissions.Users.ManagePermissions)]
    [UnitOfWork(isTransactional: true)]
    public virtual async Task UpdateDirectUserAsync(Guid id, UpdatePermissionsDto input)
    {
        const string providerName = UserPermissionValueProvider.ProviderName;
        var key = id.ToString();
        await LockUserAsync(id);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in input.Permissions)
            if (item == null || string.IsNullOrWhiteSpace(item.Name) || !names.Add(item.Name))
                throw new AbpValidationException("个人授权不可提交重复或空白权限。");

        var available = await base.GetAsync(providerName, key);
        names.ExceptWith(available.Groups.SelectMany(group => group.Permissions)
            .Where(item => item.IsEditable).Select(item => item.Name));
        if (names.Count != 0) throw new AbpAuthorizationException();

        var users = LazyServiceProvider.LazyGetRequiredService<UserPermissionManagementProvider>();
        foreach (var item in input.Permissions)
            await users.SetAsync(item.Name, key, item.IsGranted);
    }

    private async Task LockUserAsync(Guid id)
    {
        await CheckProviderPolicy(UserPermissionValueProvider.ProviderName);
        await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>().EnsureVisibleAsync(id, EmployeeDirectoryPermissions.ManagePermissions);
        await LazyServiceProvider.LazyGetRequiredService<IDirectUserPermissionTarget>().LockAsync(id);
    }

    [UnitOfWork(isTransactional: true)]
    public override async Task UpdateAsync(string providerName, string providerKey, UpdatePermissionsDto input)
    {
        if (providerName == RolePermissionValueProvider.ProviderName)
        {
            await CheckProviderPolicy(providerName);
            throw new BusinessException(AbpAdminDomainErrorCodes.Identity.RolePermissionIdRequired);
        }

        if (providerName == UserPermissionValueProvider.ProviderName)
        {
            if (!Guid.TryParse(providerKey, out var id)) throw new AbpAuthorizationException();
            await LockUserAsync(id);
            providerKey = id.ToString();
        }
        await base.UpdateAsync(providerName, providerKey, input);
    }
}
