using System;
using System.Collections.Generic;
using AbpAdmin.AuditLogs;
using AbpAdmin.Files;
using AbpAdmin.Gdpr;
using AbpAdmin.Localization;

namespace AbpAdmin.ScheduledJobs;

public static class HostOnlyScheduledJobTypes
{
    public static readonly HashSet<string> All =
    [
        LanguageSyncJobHandler.JobTypeName,
        AuditLogExportCleanupJobHandler.JobTypeName,
        GdprRequestCleanupJobHandler.JobTypeName,
        ScheduledJobExecutionCleanupJobHandler.JobTypeName,
        ThumbnailBackfillJobHandler.JobTypeName,
        ScheduledJobConsts.BroadcastNotificationWatchdogJobType,
        ScheduledJobConsts.OrderStatusSyncJobType,
        ScheduledJobConsts.BalanceAuditJobType,
        ScheduledJobConsts.VaultAuditJobType,
    ];

    public static bool IsAllowed(Guid? tenantId, string jobType) =>
        tenantId == null || !All.Contains(jobType);
}
