using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ScheduledJobs;
using Microsoft.Extensions.Logging;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;

namespace AbpAdmin.Notifications;

[ExposeServices(typeof(IScheduledJobHandler))]
public class BroadcastNotificationWatchdogJobHandler : IScheduledJobHandler, ITransientDependency
{
    public const string JobTypeName = ScheduledJobConsts.BroadcastNotificationWatchdogJobType;

    public static readonly TimeSpan StuckThreshold = TimeSpan.FromHours(1);

    public static readonly TimeSpan RequeueGuardWindow = TimeSpan.FromMinutes(30);

    public const string WatchdogRequeuedAtPropertyName = "WatchdogRequeuedAt";

    public string JobType => JobTypeName;

    public string DisplayNameKey => "ScheduledJobType:BroadcastNotificationWatchdog";

    private readonly IRepository<NotificationBroadcast, Guid> _broadcastRepository;
    private readonly IBackgroundJobManager _backgroundJobManager;
    private readonly IAsyncQueryableExecuter _asyncExecuter;
    private readonly IDataFilter _dataFilter;
    private readonly IClock _clock;
    private readonly ILogger<BroadcastNotificationWatchdogJobHandler> _logger;

    public BroadcastNotificationWatchdogJobHandler(
        IRepository<NotificationBroadcast, Guid> broadcastRepository,
        IBackgroundJobManager backgroundJobManager,
        IAsyncQueryableExecuter asyncExecuter,
        IDataFilter dataFilter,
        IClock clock,
        ILogger<BroadcastNotificationWatchdogJobHandler> logger)
    {
        _broadcastRepository = broadcastRepository;
        _backgroundJobManager = backgroundJobManager;
        _asyncExecuter = asyncExecuter;
        _dataFilter = dataFilter;
        _clock = clock;
        _logger = logger;
    }

    public virtual async Task ExecuteAsync(ScheduledJobContext context)
    {
        using (_dataFilter.Disable<IMultiTenant>())
        {
            var cutoff = _clock.Now - StuckThreshold;

            var queryable = await _broadcastRepository.GetQueryableAsync();
            var stuckBroadcasts = await _asyncExecuter.ToListAsync(
                queryable.Where(b =>
                    b.State == NotificationBroadcastStates.Running &&
                    (b.LastModificationTime == null || b.LastModificationTime < cutoff)));

            foreach (var broadcast in stuckBroadcasts)
            {
                if (IsWithinRequeueGuardWindow(broadcast))
                {
                    _logger.LogInformation(
                        "广播 {BroadcastId}（租户 {TenantId}）在 {Window} 防重入窗口内已重入队过，本次跳过。",
                        broadcast.Id, broadcast.TenantId, RequeueGuardWindow);
                    continue;
                }

                broadcast.ExtraProperties[WatchdogRequeuedAtPropertyName] = DateTime.UtcNow.ToString("O");
                await _broadcastRepository.UpdateAsync(broadcast, autoSave: true);

                await _backgroundJobManager.EnqueueAsync(
                    new BroadcastNotificationJobArgs(broadcast.TenantId, broadcast.Id));

                _logger.LogWarning(
                    "广播 {BroadcastId}（租户 {TenantId}）Running 停滞超过 {Threshold}，已按持久化游标重新入队续跑。",
                    broadcast.Id, broadcast.TenantId, StuckThreshold);
            }
        }
    }

    protected virtual bool IsWithinRequeueGuardWindow(NotificationBroadcast broadcast)
    {
        return TryGetWatchdogRequeuedAt(broadcast, out var requeuedAt) &&
               DateTime.UtcNow - requeuedAt < RequeueGuardWindow;
    }

    protected virtual bool TryGetWatchdogRequeuedAt(NotificationBroadcast broadcast, out DateTime requeuedAt)
    {
        requeuedAt = default;

        if (!broadcast.ExtraProperties.TryGetValue(WatchdogRequeuedAtPropertyName, out var raw) || raw == null)
        {
            return false;
        }

        switch (raw)
        {
            case DateTime dateTime:
                requeuedAt = dateTime.Kind == DateTimeKind.Unspecified
                    ? DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)
                    : dateTime.ToUniversalTime();
                return true;
            case string text:
                return DateTime.TryParse(text, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out requeuedAt);
            default:
                return false;
        }
    }
}
