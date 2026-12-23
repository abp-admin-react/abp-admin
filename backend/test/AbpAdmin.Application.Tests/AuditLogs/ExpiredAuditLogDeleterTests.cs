using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ScheduledJobs;
using AbpAdmin.Settings;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.AuditLogging;
using Volo.Abp.Modularity;
using Volo.Abp.SettingManagement;
using Xunit;

namespace AbpAdmin.AuditLogs;

public abstract class ExpiredAuditLogDeleterTests<TStartupModule> : AuditLogTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly ISettingManager _settingManager;

    protected ExpiredAuditLogDeleterTests()
    {
        _auditLogRepository = GetRequiredService<IAuditLogRepository>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    private IScheduledJobHandler GetCleanupHandler()
    {
        return ServiceProvider
            .GetServices<IScheduledJobHandler>()
            .First(x => x.JobType == AuditLogCleanupJobHandler.JobTypeName);
    }

    private async Task<bool> LogExistsAsync(Guid id)
    {
        return await WithUnitOfWorkAsync(async () =>
        {
            return await _auditLogRepository.FindAsync(id) != null;
        });
    }

    private Task DeleteLogQuietlyAsync(Guid id)
    {
        return WithUnitOfWorkAsync(async () =>
        {
            if (await _auditLogRepository.FindAsync(id) != null)
            {
                await _auditLogRepository.DeleteAsync(id);
            }
        });
    }

    [Fact]
    public async Task Should_Delete_Expired_Logs_When_Host_Switch_Enabled()
    {
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Audit.ExpiredItemDeletionEnabled, "true");
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Audit.ExpiredItemDeletionPeriodDays, "1");

        var marker = $"/cleanup-test/{Guid.NewGuid():N}";
        var expiredLog = await CreateAuditLogAsync(DateTime.UtcNow.AddDays(-3), marker);
        var recentLog = await CreateAuditLogAsync(DateTime.UtcNow, marker);

        try
        {
            await GetCleanupHandler().ExecuteAsync(new ScheduledJobContext
            {
                ScheduledJobId = Guid.NewGuid(),
                TenantId = null,
                JobType = AuditLogCleanupJobHandler.JobTypeName
            });

            (await LogExistsAsync(expiredLog.Id)).ShouldBeFalse();
            (await LogExistsAsync(recentLog.Id)).ShouldBeTrue();
        }
        finally
        {
            await _settingManager.SetGlobalAsync(AbpAdminSettings.Audit.ExpiredItemDeletionPeriodDays, "30");
            await _settingManager.SetGlobalAsync(AbpAdminSettings.Audit.ExpiredItemDeletionEnabled, "true");
            await DeleteLogQuietlyAsync(recentLog.Id);
        }
    }

    [Fact]
    public async Task Should_Not_Delete_When_Host_Switch_Disabled()
    {
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Audit.ExpiredItemDeletionEnabled, "false");
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Audit.ExpiredItemDeletionPeriodDays, "1");

        var marker = $"/cleanup-test/{Guid.NewGuid():N}";
        var expiredLog = await CreateAuditLogAsync(DateTime.UtcNow.AddDays(-3), marker);

        try
        {
            await GetCleanupHandler().ExecuteAsync(new ScheduledJobContext
            {
                ScheduledJobId = Guid.NewGuid(),
                TenantId = null,
                JobType = AuditLogCleanupJobHandler.JobTypeName
            });

            (await LogExistsAsync(expiredLog.Id)).ShouldBeTrue();
        }
        finally
        {
            await _settingManager.SetGlobalAsync(AbpAdminSettings.Audit.ExpiredItemDeletionEnabled, "true");
            await _settingManager.SetGlobalAsync(AbpAdminSettings.Audit.ExpiredItemDeletionPeriodDays, "30");
            await DeleteLogQuietlyAsync(expiredLog.Id);
        }
    }
}
