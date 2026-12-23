using System;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.ScheduledJobs;

public class ScheduledJobExecution : Entity<Guid>, IMultiTenant, IHasCreationTime
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual Guid ScheduledJobId { get; protected set; }

    public virtual DateTime StartTime { get; protected set; }

    public virtual DateTime? EndTime { get; protected set; }

    public virtual bool Success { get; protected set; }

    public virtual string? Message { get; protected set; }

    public virtual long DurationMs { get; protected set; }

    public virtual DateTime CreationTime { get; protected set; }

    protected ScheduledJobExecution()
    {
    }

    public ScheduledJobExecution(
        Guid id,
        Guid? tenantId,
        Guid scheduledJobId,
        DateTime startTime,
        DateTime? endTime,
        bool success,
        string? message,
        long durationMs,
        DateTime creationTime)
        : base(id)
    {
        TenantId = tenantId;
        ScheduledJobId = scheduledJobId;
        StartTime = startTime;
        EndTime = endTime;
        Success = success;
        Message = message?.Truncate(ScheduledJobConsts.MaxMessageLength);
        DurationMs = durationMs;
        CreationTime = creationTime;
    }
}
