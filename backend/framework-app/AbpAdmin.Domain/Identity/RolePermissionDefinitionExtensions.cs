using Volo.Abp.Authorization.Permissions;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Identity;

public static class RolePermissionDefinitionExtensions
{
    private const string ExplicitAdminGrant = "AbpAdmin.RequireExplicitAdminGrant";

    public static bool IsAvailableToRoles(this PermissionDefinition permission, MultiTenancySides side) =>
        permission.IsEnabled && (permission.MultiTenancySide & side) != 0 &&
        (permission.Providers.Count == 0 || permission.Providers.Contains(RolePermissionValueProvider.ProviderName));

    /// <summary>敏感权限仍可单独授予角色，管理员初始化和升级不会自动授予。</summary>
    public static PermissionDefinition RequireExplicitAdminGrant(this PermissionDefinition permission) =>
        permission.WithProperty(ExplicitAdminGrant, true);

    public static bool IsGrantedToAdminByDefault(this PermissionDefinition permission, MultiTenancySides side) =>
        permission.IsAvailableToRoles(side) && permission[ExplicitAdminGrant] is not true;
}
