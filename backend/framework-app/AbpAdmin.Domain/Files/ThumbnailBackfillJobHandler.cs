using System.Threading.Tasks;
using AbpAdmin.ScheduledJobs;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Files;

[ExposeServices(typeof(IScheduledJobHandler))]
public class ThumbnailBackfillJobHandler : IScheduledJobHandler, ITransientDependency
{
    public const string JobTypeName = "AbpAdmin.ThumbnailBackfill";

    public string JobType => JobTypeName;

    public string DisplayNameKey => "ScheduledJobType:ThumbnailBackfill";

    private readonly FileThumbnailBackfillManager _backfillManager;

    public ThumbnailBackfillJobHandler(FileThumbnailBackfillManager backfillManager)
    {
        _backfillManager = backfillManager;
    }

    public virtual async Task ExecuteAsync(ScheduledJobContext context)
    {
        await _backfillManager.EnqueuePendingAndMissingAsync(context.CancellationToken);
    }
}
