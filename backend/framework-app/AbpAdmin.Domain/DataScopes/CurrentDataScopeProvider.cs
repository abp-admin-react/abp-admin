using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using P = AbpAdmin.Identity.EmployeeDirectoryPermissions;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Roles;
using Volo.Abp.Users;

namespace AbpAdmin.DataScopes;

public class CurrentDataScopeProvider : ICurrentDataScopeProvider, ITransientDependency
{
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentTenant _currentTenant;
    private readonly IReadOnlyRepository<PermissionGrant, Guid> _grants;
    private readonly IIdentityUserRepository _userRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitQueryRepository;
    private readonly IRepository<RoleDataScope, Guid> _roleDataScopeRepository;
    private readonly IAsyncQueryableExecuter _asyncExecuter;

    public CurrentDataScopeProvider(
        ICurrentUser currentUser,
        ICurrentTenant currentTenant,
        IReadOnlyRepository<PermissionGrant, Guid> grants,
        IIdentityUserRepository userRepository,
        IRepository<OrganizationUnit, Guid> organizationUnitQueryRepository,
        IRepository<RoleDataScope, Guid> roleDataScopeRepository,
        IAsyncQueryableExecuter asyncExecuter)
    {
        _currentUser = currentUser;
        _currentTenant = currentTenant;
        _grants = grants;
        _userRepository = userRepository;
        _organizationUnitQueryRepository = organizationUnitQueryRepository;
        _roleDataScopeRepository = roleDataScopeRepository;
        _asyncExecuter = asyncExecuter;
    }

    private static readonly string[] EmployeePermissions =
    [
        P.Query, P.ViewContact, P.ViewSecurity, P.Export, P.Update, P.Delete,
        P.ManageAccess, P.ManageDepartments, P.ManageRoles, P.ManagePermissions, P.Impersonate
    ];

    public async Task<DataScopeSnapshot> GetAsync()
    {
        if (!_currentUser.IsAuthenticated || _currentUser.Id is not { } userId)
            return new(false, false, [], null);
        var roles = _currentUser.Roles;
        if (roles.Contains(AbpRoleConsts.AdminRoleName, StringComparer.OrdinalIgnoreCase))
            return new(true, false, [], userId);

        var scopes = await LoadAsync(DataScopePurposeEnum.Business, roles, userId);
        return Merge(scopes.Values, false, userId);
    }

    public async Task<DataScopeSnapshot> GetEmployeeAsync() => (await GetEmployeeScopesAsync())[P.Query];

    public async Task<IReadOnlyDictionary<string, DataScopeSnapshot>> GetEmployeeScopesAsync()
    {
        var tenant = _currentTenant.Id;
        if (!_currentUser.IsAuthenticated || _currentUser.Id is not { } userId || _currentUser.TenantId != tenant)
            return EmployeePermissions.ToDictionary(p => p, _ => new DataScopeSnapshot(false, false, [], null));

        var roles = (await _userRepository.GetRoleNamesAsync(userId)).ToArray();
        if (roles.Contains(AbpRoleConsts.AdminRoleName, StringComparer.OrdinalIgnoreCase))
            return EmployeePermissions.ToDictionary(p => p, _ => new DataScopeSnapshot(true, false, [], userId));

        var userKey = userId.ToString();
        var grants = await _asyncExecuter.ToListAsync((await _grants.GetQueryableAsync())
            .Where(g => g.TenantId == tenant && EmployeePermissions.Contains(g.Name) &&
                (g.ProviderName == RolePermissionValueProvider.ProviderName && roles.Contains(g.ProviderKey) ||
                 g.ProviderName == UserPermissionValueProvider.ProviderName && g.ProviderKey == userKey))
            .Select(g => new { g.Name, g.ProviderName, g.ProviderKey }));
        var byPermission = grants.Where(g => g.ProviderName == RolePermissionValueProvider.ProviderName)
            .ToLookup(g => g.Name, g => g.ProviderKey);
        var personal = grants.Where(g => g.ProviderName == UserPermissionValueProvider.ProviderName)
            .Select(g => g.Name).ToHashSet();
        var readers = byPermission[P.Query].ToHashSet();
        var scopes = await LoadAsync(DataScopePurposeEnum.Employees, readers.ToArray(), userId);

        var result = new Dictionary<string, DataScopeSnapshot>();
        foreach (var permission in EmployeePermissions)
        {
            var matching = byPermission[permission].Where(readers.Contains).Distinct().ToArray();
            var self = personal.Contains(permission) || matching.Any(role => !scopes.ContainsKey(role));
            result[permission] = Merge(matching.Where(scopes.ContainsKey).Select(role => scopes[role]), self, userId);
        }
        return result;
    }

    public async Task<IReadOnlyList<DataScopeSnapshot>> GetEmployeeGrantLimitsAsync(
        string roleName, IReadOnlyDictionary<string, bool>? changes = null)
    {
        if (changes != null && !EmployeePermissions.Any(p => changes.GetValueOrDefault(p))) return [];

        var tenant = _currentTenant.Id;
        var assigned = await _asyncExecuter.ToListAsync((await _grants.GetQueryableAsync())
            .Where(g => g.TenantId == tenant && g.ProviderName == RolePermissionValueProvider.ProviderName &&
                g.ProviderKey == roleName && EmployeePermissions.Contains(g.Name)).Select(g => g.Name));
        var rights = await GetEmployeeScopesAsync();
        if (changes == null)
        {
            if (!assigned.Contains(P.Query)) return [rights[P.Query]];
            return assigned.Select(p => rights[p]).ToArray();
        }

        var hadQuery = assigned.Contains(P.Query);
        if (!changes.GetValueOrDefault(P.Query, hadQuery)) return [];
        return EmployeePermissions.Where(p => changes.GetValueOrDefault(p, assigned.Contains(p)) &&
                (!hadQuery || !assigned.Contains(p)))
            .Select(p => rights[p]).ToArray();
    }

    private static DataScopeSnapshot Merge(IEnumerable<DataScopeSnapshot> source, bool self, Guid userId)
    {
        var departments = new HashSet<Guid>();
        foreach (var scope in source)
        {
            if (scope.IsAll) return new(true, false, [], userId);
            self |= scope.SelfOnly;
            departments.UnionWith(scope.OrganizationUnitIds);
        }
        return new(false, self, departments.ToArray(), userId);
    }

    private async Task<Dictionary<string, DataScopeSnapshot>> LoadAsync(
        DataScopePurposeEnum purpose, string[] roles, Guid userId)
    {
        if (roles.Length == 0) return [];
        var tenant = _currentTenant.Id;
        var rows = await _asyncExecuter.ToListAsync((await _roleDataScopeRepository.GetQueryableAsync())
            .Where(s => s.TenantId == tenant && s.Purpose == purpose && roles.Contains(s.RoleName))
            .Select(s => new
            {
                s.RoleName,
                s.ScopeType,
                Custom = s.CustomOrganizationUnits.Select(ou => ou.OrganizationUnitId).ToArray()
            }));

        Guid[] current = [], descendants = [];
        if (rows.Any(r => r.ScopeType is DataScopeTypeEnum.CurrentOu or DataScopeTypeEnum.CurrentOuAndChildren))
        {
            var units = await _userRepository.GetOrganizationUnitsAsync(userId);
            current = units.Select(u => u.Id).ToArray();
            var codes = units.Select(u => u.Code).Where(c => !string.IsNullOrEmpty(c)).ToArray();
            if (codes.Length != 0 && rows.Any(r => r.ScopeType == DataScopeTypeEnum.CurrentOuAndChildren))
            {
                var children = await _asyncExecuter.ToListAsync((await _organizationUnitQueryRepository.GetQueryableAsync())
                    .Where(u => u.TenantId == tenant && codes.Any(prefix => u.Code.StartsWith(prefix))).Select(u => u.Id));
                descendants = current.Union(children).ToArray();
            }
            else descendants = current;
        }

        return rows.ToDictionary(r => r.RoleName, r => new DataScopeSnapshot(
            r.ScopeType == DataScopeTypeEnum.All, r.ScopeType == DataScopeTypeEnum.SelfOnly,
            r.ScopeType switch
            {
                DataScopeTypeEnum.Custom => r.Custom,
                DataScopeTypeEnum.CurrentOu => current,
                DataScopeTypeEnum.CurrentOuAndChildren => descendants,
                _ => []
            }, userId));
    }
}
