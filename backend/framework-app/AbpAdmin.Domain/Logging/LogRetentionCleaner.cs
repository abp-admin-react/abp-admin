using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.OperationLogs;
using Volo.Abp.AuditLogging;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace AbpAdmin.Logging;

public class LogRetentionCleaner : ITransientDependency
{
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IRepository<OperationLog, Guid> _operationLogRepository;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IClock _clock;
    private readonly IAsyncQueryableExecuter _asyncExecuter;
    private readonly IDataFilter _dataFilter;

    public LogRetentionCleaner(
        IUnitOfWorkManager unitOfWorkManager,
        IRepository<OperationLog, Guid> operationLogRepository,
        IAuditLogRepository auditLogRepository,
        IClock clock,
        IAsyncQueryableExecuter asyncExecuter,
        IDataFilter dataFilter)
    {
        _unitOfWorkManager = unitOfWorkManager;
        _operationLogRepository = operationLogRepository;
        _auditLogRepository = auditLogRepository;
        _clock = clock;
        _asyncExecuter = asyncExecuter;
        _dataFilter = dataFilter;
    }

    public async Task<long> CleanAsync(LogRetentionOptions options, CancellationToken cancellationToken = default)
    {
        return await CleanOperationLogsAsync(options, cancellationToken)
             + await CleanAuditLogsAsync(options, cancellationToken);
    }

    public async Task<long> CleanOperationLogsAsync(LogRetentionOptions options, CancellationToken cancellationToken = default)
    {
        var cutoff = CutoffOrNull(options.OperationLogRetentionDays);
        return cutoff == null
            ? 0
            : await DeleteExpiredBatchesAsync(
                _operationLogRepository, x => x.ExecutionTime < cutoff.Value, options, cancellationToken);
    }

    public async Task<long> CleanAuditLogsAsync(LogRetentionOptions options, CancellationToken cancellationToken = default)
    {
        var cutoff = CutoffOrNull(options.AuditLogRetentionDays);
        return cutoff == null
            ? 0
            : await DeleteExpiredBatchesAsync(
                _auditLogRepository, x => x.ExecutionTime < cutoff.Value, options, cancellationToken);
    }

    private static int BoundBatchSize(LogRetentionOptions options)
        => Math.Max(0, options.BatchSize);

    private DateTime? CutoffOrNull(int retentionDays)
        => retentionDays > 0 ? _clock.Now.AddDays(-retentionDays) : null;

    private async Task<long> DeleteExpiredBatchesAsync<TEntity>(
        IRepository<TEntity, Guid> repository,
        Expression<Func<TEntity, bool>> expired,
        LogRetentionOptions options,
        CancellationToken cancellationToken)
        where TEntity : Entity<Guid>
    {
        var batchSize = options.BatchSize;
        long removed = 0;
        using (_dataFilter.Disable<IMultiTenant>())
        {
            while (true)
            {
                List<TEntity> batch;
                using (var uow = _unitOfWorkManager.Begin(requiresNew: true))
                {
                    var query = (await repository.GetQueryableAsync())
                        .Where(expired)
                        .OrderBy(x => x.Id)
                        .Take(BoundBatchSize(options));
                    batch = await _asyncExecuter.ToListAsync(query, cancellationToken);
                    if (batch.Count == 0)
                    {
                        break;
                    }

                    await repository.DeleteManyAsync(batch, autoSave: false, cancellationToken: cancellationToken);
                    await uow.CompleteAsync(cancellationToken);
                }

                removed += batch.Count;
                if (batch.Count < batchSize)
                {
                    break;
                }
            }
        }

        return removed;
    }
}
