namespace AbpAdmin.DataDictionaries;

public static class AbpAdminDictionaryCodes
{
    public const string Gender = "Gender";
    public const string EnabledStatus = "EnabledStatus";
    public const string NotificationMethod = "NotificationMethod";
    public const string AuditLogHttpMethod = "AuditLogHttpMethod";
    public const string ScheduledJobResult = "ScheduledJobResult";
    public const string GdprRequestState = "GdprRequestState";

    public static readonly string[] All =
    [
        Gender, EnabledStatus, NotificationMethod, AuditLogHttpMethod, ScheduledJobResult, GdprRequestState
    ];

    public static class EnabledStatusItems
    {
        public const string Enabled = "Enabled";
        public const string Disabled = "Disabled";
    }
}
