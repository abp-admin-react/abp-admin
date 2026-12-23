using System;
using System.Threading.Tasks;
using AbpAdmin.ScheduledJobs;
using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;

namespace AbpAdmin.Gdpr;

[ExposeServices(typeof(IScheduledJobHandler))]
public class GdprRequestCleanupJobHandler : IScheduledJobHandler, ITransientDependency
{
    public const string JobTypeName = "AbpAdmin.GdprRequestCleanup";

    public string JobType => JobTypeName;

    public string DisplayNameKey => "ScheduledJobType:GdprRequestCleanup";

    private readonly IRepository<GdprRequest, Guid> _requestRepository;
    private readonly IRepository<GdprInfo, Guid> _infoRepository;
    private readonly IClock _clock;
    private readonly AbpAdminGdprOptions _gdprOptions;
    private readonly IDataFilter _dataFilter;

    public GdprRequestCleanupJobHandler(
        IRepository<GdprRequest, Guid> requestRepository,
        IRepository<GdprInfo, Guid> infoRepository,
        IClock clock,
        IOptions<AbpAdminGdprOptions> gdprOptions,
        IDataFilter dataFilter)
    {
        _requestRepository = requestRepository;
        _infoRepository = infoRepository;
        _clock = clock;
        _gdprOptions = gdprOptions.Value;
        _dataFilter = dataFilter;
    }

    public virtual async Task ExecuteAsync(ScheduledJobContext context)
    {
        var cutoff = _clock.Now.AddDays(-_gdprOptions.RetentionDays);

        using (_dataFilter.Disable<IMultiTenant>())
        {
            var expiredRequests = await _requestRepository.GetListAsync(x => x.CreationTime < cutoff);

            foreach (var request in expiredRequests)
            {
                await _infoRepository.DeleteAsync(x => x.RequestId == request.Id);
                await _requestRepository.DeleteAsync(request);
            }
        }
    }
}
