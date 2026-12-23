namespace AbpAdmin.Logging;

public class LogRetentionOptions
{
    public int OperationLogRetentionDays { get; set; }

    public int AuditLogRetentionDays { get; set; }

    public int BatchSize { get; set; } = 1000;
}
