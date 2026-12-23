namespace AbpAdmin.AuditLogs;

public static class AuditLoggingEntityTypes
{
    public static readonly string[] ChangeHistoryEnabled =
    {
        "Volo.Abp.Identity.IdentityUser",
        "Volo.Abp.Identity.IdentityRole",
        "Volo.Abp.TenantManagement.Tenant"
    };
}
