using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.ScheduledJobs;
using AbpAdmin.Settings;
using Volo.Abp.AuditLogging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;
using Volo.Abp.TenantManagement;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace AbpAdmin.AuditLogs;

[ExposeServices(typeof(IScheduledJobHandler))]
public class AuditLogCleanupJobHandler : IScheduledJobHandler, ITransientDependency
{
    public const string JobTypeName = "AbpAdmin.AuditLogCleanup";

    public const int DeleteBatchSize = 1000;

    public string JobType => JobTypeName;

    public string DisplayNameKey => "ScheduledJobType:AuditLogCleanup";

    private readonly ISettingProvider _settingProvider;
    private readonly ICurrentTenant _currentTenant;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly IClock _clock;

    public AuditLogCleanupJobHandler(
        ISettingProvider settingProvider,
        ICurrentTenant currentTenant,
        IUnitOfWorkManager unitOfWorkManager,
        IAuditLogRepository auditLogRepository,
        ITenantRepository tenantRepository,
        IClock clock)
    {
        _settingProvider = settingProvider;
        _currentTenant = currentTenant;
        _unitOfWorkManager = unitOfWorkManager;
        _auditLogRepository = auditLogRepository;
        _tenantRepository = tenantRepository;
        _clock = clock;
    }

    public virtual async Task ExecuteAsync(ScheduledJobContext context)
    {
        var hostEnabled = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Audit.ExpiredItemDeletionEnabled);
        if (hostEnabled != "true")
        {
            return;
        }

        if (context.TenantId.HasValue)
        {
            await DeleteExpiredForCurrentTenantAsync(context.CancellationToken);
            return;
        }

        var tenants = await _tenantRepository.GetListAsync();
        foreach (var tenant in tenants)
        {
            using (_currentTenant.Change(tenant.Id))
            {
                await DeleteExpiredForCurrentTenantAsync(context.CancellationToken);
            }
        }

        using (_currentTenant.Change(null))
        {
            await DeleteExpiredForCurrentTenantAsync(context.CancellationToken);
        }
    }

    private async Task DeleteExpiredForCurrentTenantAsync(CancellationToken cancellationToken)
    {
        var daysStr = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Audit.ExpiredItemDeletionPeriodDays);
        if (!int.TryParse(daysStr, out var days) || days <= 0)
        {
            return;
        }

        var cutoff = _clock.Now.AddDays(-days);

        using (var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var expiredLogs = await _auditLogRepository.GetListAsync(
                    maxResultCount: DeleteBatchSize,
                    endTime: cutoff,
                    cancellationToken: cancellationToken);

                if (expiredLogs.Count == 0)
                {
                    break;
                }

                var expiredLogIds = expiredLogs.Select(x => x.Id).ToList();

                await _auditLogRepository.DeleteManyAsync(
                    expiredLogIds,
                    autoSave: false,
                    cancellationToken: cancellationToken);

                await uow.SaveChangesAsync(cancellationToken);

                if (expiredLogs.Count < DeleteBatchSize)
                {
                    break;
                }
            }

            await uow.CompleteAsync(cancellationToken);
        }
    }
}
