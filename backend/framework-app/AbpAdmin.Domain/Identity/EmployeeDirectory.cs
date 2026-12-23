using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using AbpAdmin.DataScopes;
using Volo.Abp.Authorization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Identity;

/// <summary>仅用于后台员工管理。登录、凭据校验和本人资料继续使用原始身份仓储。</summary>
public sealed class EmployeeDirectory(
    IRepository<IdentityUser, Guid> users,
    ICurrentTenant tenant,
    IPermissionChecker permissions,
    ICurrentDataScopeProvider scopes) : ITransientDependency
{
    public async Task<IQueryable<IdentityUser>> QueryAsync(params string[] required)
    {
        var query = await TenantUsersAsync();
        if (!await permissions.IsGrantedAsync(EmployeeDirectoryPermissions.Query))
            return query.Where(_ => false);

        var access = await scopes.GetEmployeeScopesAsync();
        query = Filter(query, access[EmployeeDirectoryPermissions.Query]);
        foreach (var permission in required)
        {
            if (!access.TryGetValue(permission, out var scope) || !await permissions.IsGrantedAsync(permission))
                return query.Where(_ => false);
            query = Filter(query, scope);
        }
        return query;
    }

    public async Task<(IQueryable<IdentityUser> Users, IReadOnlyDictionary<string, DataScopeSnapshot> Rights)> GetGridAsync()
    {
        var query = await TenantUsersAsync();
        var access = await scopes.GetEmployeeScopesAsync();
        var granted = await permissions.IsGrantedAsync(access.Keys.ToArray());
        var none = new DataScopeSnapshot(false, false, [], null);
        var effective = access.ToDictionary(x => x.Key, x =>
            granted.Result.GetValueOrDefault(x.Key) == PermissionGrantResult.Granted ? x.Value : none);
        return (Filter(query, effective[EmployeeDirectoryPermissions.Query]), effective);
    }

    private async Task<IQueryable<IdentityUser>> TenantUsersAsync()
    {
        var tenantId = tenant.Id;
        return (await users.GetQueryableAsync()).Where(u => u.TenantId == tenantId);
    }

    public static IQueryable<IdentityUser> Filter(IQueryable<IdentityUser> query, DataScopeSnapshot scope)
    {
        if (scope.IsAll) return query;
        var departments = scope.OrganizationUnitIds.ToArray();
        var self = scope.SelfOnly ? scope.UserId : null;
        if (departments.Length == 0) return query.Where(u => u.Id == self);
        return query.Where(u => u.Id == self ||
            u.OrganizationUnits.Any(m => departments.Contains(m.OrganizationUnitId)));
    }

    public async Task<bool> CanSeeAsync(Guid id, params string[] required) =>
        await users.AsyncExecuter.AnyAsync((await QueryAsync(required)).Where(u => u.Id == id));

    public async Task EnsureVisibleAsync(Guid id, params string[] required)
    {
        if (!await CanSeeAsync(id, required)) throw new AbpAuthorizationException();
    }

    public static string ScopeVersion(IReadOnlyDictionary<string, DataScopeSnapshot> scopes, params string[] permissions)
    {
        var keys = permissions.Length == 0 ? scopes.Keys : permissions;
        var value = string.Join("|", keys.Order(StringComparer.Ordinal).Select(name =>
        {
            var scope = scopes[name];
            return name + "=" + (scope.IsAll ? "all" : $"{scope.SelfOnly}:{string.Join(",", scope.OrganizationUnitIds.Order())}");
        }));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }
}
