namespace AbpAdmin.ScheduledJobs;

public static class ScheduledJobConsts
{
    public const string BroadcastNotificationWatchdogJobType = "AbpAdmin.BroadcastNotificationWatchdog";

    public const string HttpProbeJobType = "AbpAdmin.HttpProbe";

    public const string OrderStatusSyncJobType = "AbpAdmin.OrderStatusSync";

    public const string BalanceAuditJobType = "AbpAdmin.BalanceAudit";

    public const string VaultAuditJobType = "AbpAdmin.ChainVaultAudit";

    public const int MaxNameLength = 128;

    public const int MaxJobTypeLength = 128;

    public const int MaxCronExpressionLength = 64;

    public const int MaxDescriptionLength = 512;

    public const int MaxMessageLength = 4000;
}
