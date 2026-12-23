using System;
using System.Threading;
using System.Threading.Tasks;

namespace AbpAdmin.ScheduledJobs;

public interface IScheduledJobHandler
{
    string JobType { get; }

    string DisplayNameKey { get; }

    Task ExecuteAsync(ScheduledJobContext context);
}

public class ScheduledJobContext
{
    public Guid ScheduledJobId { get; init; }

    public Guid? TenantId { get; init; }

    public string JobType { get; init; } = default!;

    public string? Payload { get; init; }

    public CancellationToken CancellationToken { get; init; }
}
