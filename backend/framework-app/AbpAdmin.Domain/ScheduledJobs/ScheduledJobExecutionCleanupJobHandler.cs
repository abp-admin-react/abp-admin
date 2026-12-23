using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Linq;
using Volo.Abp.Timing;

namespace AbpAdmin.ScheduledJobs;

[ExposeServices(typeof(IScheduledJobHandler))]
public class ScheduledJobExecutionCleanupJobHandler : IScheduledJobHandler, ITransientDependency
{
    public const string JobTypeName = "AbpAdmin.ScheduledJobExecutionCleanup";

    public const int RetentionDays = 30;

    public const int DeleteBatchSize = 1000;

    public string JobType => JobTypeName;

    public string DisplayNameKey => "ScheduledJobType:ScheduledJobExecutionCleanup";

    private readonly IRepository<ScheduledJobExecution, Guid> _executionRepository;
    private readonly IAsyncQueryableExecuter _asyncExecuter;
    private readonly IClock _clock;
    private readonly IDataFilter _dataFilter;

    public ScheduledJobExecutionCleanupJobHandler(
        IRepository<ScheduledJobExecution, Guid> executionRepository,
        IAsyncQueryableExecuter asyncExecuter,
        IClock clock,
        IDataFilter dataFilter)
    {
        _executionRepository = executionRepository;
        _asyncExecuter = asyncExecuter;
        _clock = clock;
        _dataFilter = dataFilter;
    }

    public virtual async Task ExecuteAsync(ScheduledJobContext context)
    {
        var cutoff = _clock.Now.AddDays(-RetentionDays);

        using (_dataFilter.Disable<IMultiTenant>())
        {
            while (true)
            {
                context.CancellationToken.ThrowIfCancellationRequested();

                var queryable = await _executionRepository.GetQueryableAsync();
                var expired = await _asyncExecuter.ToListAsync(
                    queryable
                        .Where(x => x.CreationTime < cutoff)
                        .OrderBy(x => x.CreationTime)
                        .Take(DeleteBatchSize),
                    context.CancellationToken);
                if (expired.Count == 0)
                {
                    break;
                }

                await _executionRepository.DeleteManyAsync(
                    expired.Select(x => x.Id),
                    autoSave: true,
                    cancellationToken: context.CancellationToken);

                if (expired.Count < DeleteBatchSize)
                {
                    break;
                }
            }
        }
    }
}
