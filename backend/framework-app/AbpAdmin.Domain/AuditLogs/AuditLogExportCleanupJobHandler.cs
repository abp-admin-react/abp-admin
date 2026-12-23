using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ScheduledJobs;
using Volo.Abp.AuditLogging;
using Volo.Abp.BlobStoring;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;

namespace AbpAdmin.AuditLogs;

[ExposeServices(typeof(IScheduledJobHandler))]
public class AuditLogExportCleanupJobHandler : IScheduledJobHandler, ITransientDependency
{
    public const string JobTypeName = "AbpAdmin.AuditLogExportCleanup";

    public const int RetentionDays = 7;

    private const string AuditExportFileNamePrefix = "audit-logs-";

    public string JobType => JobTypeName;

    public string DisplayNameKey => "ScheduledJobType:AuditLogExportCleanup";

    private readonly IRepository<AuditLogExcelFile, Guid> _excelFileRepository;
    private readonly IBlobContainer<AuditLogExportBlobContainer> _blobContainer;
    private readonly IClock _clock;
    private readonly IDataFilter _dataFilter;
    private readonly ICurrentTenant _currentTenant;

    public AuditLogExportCleanupJobHandler(
        IRepository<AuditLogExcelFile, Guid> excelFileRepository,
        IBlobContainer<AuditLogExportBlobContainer> blobContainer,
        IClock clock,
        IDataFilter dataFilter,
        ICurrentTenant currentTenant)
    {
        _excelFileRepository = excelFileRepository;
        _blobContainer = blobContainer;
        _clock = clock;
        _dataFilter = dataFilter;
        _currentTenant = currentTenant;
    }

    public virtual async Task ExecuteAsync(ScheduledJobContext context)
    {
        var cutoff = _clock.Now.AddDays(-RetentionDays);

        using (_dataFilter.Disable<IMultiTenant>())
        {
            var expiredFiles = (await _excelFileRepository.GetListAsync(
                    x => x.CreationTime < cutoff && x.FileName.StartsWith(AuditExportFileNamePrefix),
                    cancellationToken: context.CancellationToken))
                .ToList();

            foreach (var file in expiredFiles)
            {
                using (_currentTenant.Change(file.TenantId))
                {
                    await _blobContainer.DeleteAsync(file.Id.ToString(), cancellationToken: context.CancellationToken);
                }
                await _excelFileRepository.DeleteAsync(file, cancellationToken: context.CancellationToken);
            }
        }
    }
}
