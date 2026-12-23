namespace AbpAdmin.Identity;

public static class EmployeeDirectoryPermissions
{
    public const string Query = "AbpIdentity.Users";
    public const string ViewContact = "AbpAdmin.Identity.Users.ViewContact";
    public const string ViewSecurity = "AbpAdmin.Identity.Users.ViewSecurity";
    public const string Export = "AbpAdmin.Identity.Users.Export";
    public const string Update = Query + ".Update";
    public const string Delete = Query + ".Delete";
    public const string ManageDepartments = "AbpAdmin.OrganizationUnits.ManageMembers";
    public const string ManageRoles = Update + ".ManageRoles";
    public const string ManagePermissions = Query + ".ManagePermissions";
    public const string ManageAccess = "AbpAdmin.Identity.Users.ManageAccess";
    public const string Impersonate = "AbpAdmin.Impersonation.User";
}
