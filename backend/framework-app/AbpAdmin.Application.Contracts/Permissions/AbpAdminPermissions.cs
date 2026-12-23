namespace AbpAdmin.Permissions;

public static class AbpAdminPermissions
{
    public const string GroupName = "AbpAdmin";

    public static class ModuleManagement
    {
        public const string Default = Modules.DeploymentModulePermissions.Default;
        public const string Update = Modules.DeploymentModulePermissions.Update;
    }

    public static class OrganizationUnits
    {
        public const string Default = GroupName + ".OrganizationUnits";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
        public const string ManageMembers = AbpAdmin.Identity.EmployeeDirectoryPermissions.ManageDepartments;
        public const string ManageRoles = Default + ".ManageRoles";
    }

    public static class ClaimTypes
    {
        public const string Default = GroupName + ".ClaimTypes";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
    }

    public static class SecurityLogs
    {
        public const string Default = GroupName + ".SecurityLogs";
    }

    public static class Sessions
    {
        public const string Default = GroupName + ".Sessions";
        public const string Revoke = Default + ".Revoke";
    }

    public static class AuditLogs
    {
        public const string Default = GroupName + ".AuditLogs";
        public const string Export = Default + ".Export";
        public const string HandleErrors = Default + ".HandleErrors";
        public const string Restore = Default + ".Restore";
    }

    public static class OperationLogs
    {
        public const string Default = GroupName + ".OperationLogs";
    }

    public static class AuditLogging
    {
        public const string GroupPrefix = GroupName + ".AuditLogging";
        public const string ViewChangeHistoryPrefix = GroupPrefix + ".ViewChangeHistory:";
        public static string ViewChangeHistory(string entityTypeFullName)
            => ViewChangeHistoryPrefix + entityTypeFullName;
    }

    public static class OpenIddict
    {
        public const string Default = GroupName + ".OpenIddict";

        public static class Applications
        {
            public const string Default = OpenIddict.Default + ".Applications";
            public const string Create = Default + ".Create";
            public const string Update = Default + ".Update";
            public const string Delete = Default + ".Delete";
            public const string ManagePermissions = Default + ".ManagePermissions";
            public const string GenerateAccessToken = Default + ".GenerateAccessToken";
        }

        public static class Scopes
        {
            public const string Default = OpenIddict.Default + ".Scopes";
            public const string Create = Default + ".Create";
            public const string Update = Default + ".Update";
            public const string Delete = Default + ".Delete";
        }

        public static class Tokens
        {
            public const string Default = OpenIddict.Default + ".Tokens";
            public const string Revoke = Default + ".Revoke";
            public const string Prune = Default + ".Prune";
        }
    }

    public static class Editions
    {
        public const string Default = GroupName + ".Editions";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
        public const string ManageFeatures = Default + ".ManageFeatures";
    }

    public static class TextTemplates
    {
        public const string Default = GroupName + ".TextTemplates";
        public const string Update = Default + ".Update";
        public const string EditNonSandboxedContents = Default + ".EditNonSandboxedContents";
    }

    public static class Languages
    {
        public const string Default = GroupName + ".Languages";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
        public const string ChangeDefault = Default + ".ChangeDefault";
    }

    public static class LanguageTexts
    {
        public const string Default = GroupName + ".LanguageTexts";
        public const string Edit = Default + ".Edit";
    }

    public static class BackgroundJobs
    {
        public const string Default = GroupName + ".BackgroundJobs";
        public const string Delete = Default + ".Delete";
        public const string Abandon = Default + ".Abandon";
        public const string Retry = Default + ".Retry";
    }

    public static class ScheduledJobs
    {
        public const string Default = GroupName + ".ScheduledJobs";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
        public const string Trigger = Default + ".Trigger";
    }

    public static class VirtualFileExplorer
    {
        public const string Default = GroupName + ".VirtualFileExplorer";
    }

    public static class ServerMonitor
    {
        public const string Default = GroupName + ".ServerMonitor";
    }

    public static class CacheMonitor
    {
        public const string Default = GroupName + ".CacheMonitor";
        public const string Manage = Default + ".Manage";
    }

    public static class DataScopes
    {
        public const string Default = GroupName + ".DataScopes";
        public const string Manage = Default + ".Manage";
    }

    public static class Identity
    {
        public const string Default = GroupName + ".Identity";

        public static class Users
        {
            public const string Default = Identity.Default + ".Users";
            public const string ViewContact = AbpAdmin.Identity.EmployeeDirectoryPermissions.ViewContact;
            public const string ViewSecurity = AbpAdmin.Identity.EmployeeDirectoryPermissions.ViewSecurity;
            public const string ManageAccess = AbpAdmin.Identity.EmployeeDirectoryPermissions.ManageAccess;
            public const string Export = AbpAdmin.Identity.EmployeeDirectoryPermissions.Export;
        }
    }

    public static class Members
    {
        public const string Default = GroupName + ".Members";
        public const string ManageStatus = Default + ".ManageStatus";
        public const string Unlink = Default + ".Unlink";
    }

    public static class Impersonation
    {
        public const string Default = GroupName + ".Impersonation";
        public const string Tenant = Default + ".Tenant";
        public const string User = AbpAdmin.Identity.EmployeeDirectoryPermissions.Impersonate;
    }

    public static class Menus
    {
        public const string Default = GroupName + ".Menus";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
    }

    public static class TenantPackages
    {
        public const string Default = GroupName + ".TenantPackages";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
    }

    public static class SettingUi
    {
        public const string Update = GroupName + ".SettingUi.Update";
    }

}
