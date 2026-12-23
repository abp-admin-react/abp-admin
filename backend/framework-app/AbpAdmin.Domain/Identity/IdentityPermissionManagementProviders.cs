using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.PermissionManagement.Identity;

namespace AbpAdmin.Identity;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(RolePermissionManagementProvider))]
public class AbpAdminRolePermissionManagementProvider(
    IPermissionGrantRepository grants, IGuidGenerator guids, ICurrentTenant tenant, IUserRoleFinder roles)
    : RolePermissionManagementProvider(grants, guids, tenant, roles)
{
    protected override Task RevokeAsync(string name, string providerKey) =>
        IdentityGrantRevocation.RevokeAsync(PermissionGrantRepository, CurrentTenant.Id, Name, providerKey, name);
}

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(UserPermissionManagementProvider))]
public class AbpAdminUserPermissionManagementProvider(
    IPermissionGrantRepository grants, IGuidGenerator guids, ICurrentTenant tenant)
    : UserPermissionManagementProvider(grants, guids, tenant)
{
    protected override Task RevokeAsync(string name, string providerKey) =>
        IdentityGrantRevocation.RevokeAsync(PermissionGrantRepository, CurrentTenant.Id, Name, providerKey, name);
}

internal static class IdentityGrantRevocation
{
    internal static async Task RevokeAsync(
        IPermissionGrantRepository grants, Guid? tenantId, string providerName, string providerKey, string name)
    {
        using var tracking = grants.EnableTracking();
        var rows = await grants.GetListAsync([name], providerName, providerKey);
        await grants.DeleteManyAsync(rows.Where(row => row.TenantId == tenantId), autoSave: true);
    }
}
