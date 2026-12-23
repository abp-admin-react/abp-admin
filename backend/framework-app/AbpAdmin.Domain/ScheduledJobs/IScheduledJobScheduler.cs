using System;
using System.Threading;
using System.Threading.Tasks;

namespace AbpAdmin.ScheduledJobs;

public interface IScheduledJobScheduler
{
    Task ScheduleAsync(ScheduledJob job, CancellationToken cancellationToken = default);

    Task UnscheduleAsync(Guid scheduledJobId, CancellationToken cancellationToken = default);

    Task TriggerAsync(Guid scheduledJobId, CancellationToken cancellationToken = default);

    Task RunOnceAsync(Guid scheduledJobId, IServiceProvider serviceProvider, CancellationToken cancellationToken);

    Task ScheduleAllAsync(CancellationToken cancellationToken = default);
}
