using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.ScheduledJobs;

public class ScheduledJob : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual string Name { get; protected set; } = default!;

    public virtual string JobType { get; protected set; } = default!;

    public virtual string CronExpression { get; protected set; } = default!;

    public virtual bool IsEnabled { get; protected set; }

    public virtual string? Description { get; set; }

    public virtual string? Payload { get; set; }

    public virtual DateTime? LastRunTime { get; protected set; }

    public virtual bool? LastRunSuccess { get; protected set; }

    public virtual string? LastRunMessage { get; protected set; }

    public virtual DateTime? NextRunTime { get; protected set; }

    protected ScheduledJob()
    {
    }

    public ScheduledJob(
        Guid id,
        Guid? tenantId,
        string name,
        string jobType,
        string cronExpression,
        string? description = null,
        bool isEnabled = false)
        : base(id)
    {
        TenantId = tenantId;
        Name = Check.NotNullOrWhiteSpace(name, nameof(name), ScheduledJobConsts.MaxNameLength);
        JobType = Check.NotNullOrWhiteSpace(jobType, nameof(jobType), ScheduledJobConsts.MaxJobTypeLength);
        CronExpression = Check.NotNullOrWhiteSpace(cronExpression, nameof(cronExpression), ScheduledJobConsts.MaxCronExpressionLength);
        Description = description;
        IsEnabled = isEnabled;
    }

    public virtual void SetCronExpression(string cronExpression)
    {
        CronExpression = Check.NotNullOrWhiteSpace(cronExpression, nameof(cronExpression), ScheduledJobConsts.MaxCronExpressionLength);
    }

    public virtual void SetName(string name)
    {
        Name = Check.NotNullOrWhiteSpace(name, nameof(name), ScheduledJobConsts.MaxNameLength);
    }

    public virtual void Enable()
    {
        IsEnabled = true;
    }

    public virtual void Disable()
    {
        IsEnabled = false;
    }

    public virtual void RecordExecution(DateTime runTime, bool success, string? message)
    {
        LastRunTime = runTime;
        LastRunSuccess = success;
        LastRunMessage = message?.Truncate(ScheduledJobConsts.MaxMessageLength);
    }

    public virtual void SetNextRunTime(DateTime? nextRunTime)
    {
        NextRunTime = nextRunTime;
    }
}
