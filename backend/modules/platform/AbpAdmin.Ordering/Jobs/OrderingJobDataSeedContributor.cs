using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ScheduledJobs;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Uow;

namespace AbpAdmin.Ordering.Jobs;

/// <summary>种子直接写入仓储，不经过应用服务的宿主检查。租户上下文不得创建核对作业，否则会重复处理宿主订单。作业默认停用。</summary>
public class OrderingJobDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    private readonly IRepository<ScheduledJob, System.Guid> _jobRepository;
    private readonly IGuidGenerator _guidGenerator;

    public OrderingJobDataSeedContributor(
        IRepository<ScheduledJob, System.Guid> jobRepository,
        IGuidGenerator guidGenerator)
    {
        _jobRepository = jobRepository;
        _guidGenerator = guidGenerator;
    }

    [UnitOfWork]
    public virtual async Task SeedAsync(DataSeedContext context)
    {
        if (context.TenantId != null)
        {
            return;
        }

        var existingNames = (await _jobRepository.GetListAsync())
            .Select(x => x.Name)
            .ToHashSet();

        if (existingNames.Contains(ScheduledJobConsts.OrderStatusSyncJobType))
        {
            return;
        }

        await _jobRepository.InsertAsync(new ScheduledJob(
            _guidGenerator.Create(),
            context.TenantId,
            ScheduledJobConsts.OrderStatusSyncJobType,
            jobType: ScheduledJobConsts.OrderStatusSyncJobType,
            cronExpression: "0 */5 * * * ?",
            description: "订单补状态：到账核对、过期关单、第二笔到账与复活检查（每 5 分钟）",
            isEnabled: false));
    }
}
