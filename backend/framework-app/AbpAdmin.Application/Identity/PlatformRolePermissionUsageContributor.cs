using System.Collections.Generic;
using AbpAdmin.Localization;
using AbpAdmin.Menus;
using AbpAdmin.Permissions;
using Microsoft.Extensions.Localization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

[ExposeServices(typeof(IRolePermissionUsageContributor))]
public sealed class PlatformRolePermissionUsageContributor(IStringLocalizer<AbpAdminResource> localizer)
    : IRolePermissionUsageContributor, ITransientDependency
{
    public IEnumerable<RolePermissionUsage> GetUsages()
    {
        const string users = "/administration/identity/users";
        const string roles = "/administration/identity/roles";
        const string tenants = "/administration/saas/tenants";
        const string notifications = "/system/notifications";
        const string clients = "/administration/openiddict/applications";
        const string audit = "/administration/audit-logs";
        RolePermissionUsage Use(string name, string section, string description, bool individual, params string[] pages) =>
            new(name, localizer[section], localizer["RoleUsage:" + description], individual, pages);

        yield return Use(AbpAdminPermissions.Identity.Users.Default, "Permission:Identity.Users", "UserExtensions", false, users);
        yield return Use(AbpAdminPermissions.Identity.Users.Export, "Permission:Identity.Users", "ExportUsers", true, users);
        yield return Use(AbpAdminPermissions.DataScopes.Default, "Permission:DataScopes", "RoleScopes", false, roles);
        yield return Use(AbpAdminPermissions.DataScopes.Manage, "Permission:DataScopes", "ManageScopes", true, roles);
        yield return Use(AbpAdminPermissions.Impersonation.Default, "Permission:Impersonation", "Impersonation", true, users, tenants);
        yield return Use(AbpAdminPermissions.Impersonation.User, "Permission:Impersonation", "ImpersonateUser", true, users);
        yield return Use(AbpAdminPermissions.Impersonation.Tenant, "Permission:Impersonation", "ImpersonateTenant", true, tenants);
        yield return Use("EasyAbp.NotificationService.Notification", "Permission:NotificationService", "Notifications", false, notifications);
        yield return Use(AbpAdminPermissions.OpenIddict.Default, "RoleUsage:ClientAccess", "ClientPermissions", false,
            clients, "/administration/openiddict/scopes", "/administration/openiddict/token-management");
        yield return Use(AbpAdminPermissions.SettingUi.Update, "RoleUsage:Settings", "UpdateSettings", true,
            "/administration/settings", "/administration/identity/security-logs", audit, tenants, notifications);
        yield return Use(IdentityPermissions.Roles.ManagePermissions, "RoleUsage:RoleManagement", "DelegateRole", true, roles);
        yield return Use(IdentityPermissions.Users.ManagePermissions, "Permission:Identity.Users", "DelegateUser", true, users);
        yield return Use(AbpAdminPermissions.OpenIddict.Applications.ManagePermissions, "RoleUsage:ClientAccess", "DelegateClient", true, clients);
        yield return Use(AbpAdminPermissions.TextTemplates.EditNonSandboxedContents, "Permission:TextTemplates", "EditTemplate", true,
            "/administration/text-templates");
        yield return Use(AbpAdminPermissions.AuditLogs.Restore, "Permission:AuditLogs", "RestoreEntity", true, audit);
    }
}
