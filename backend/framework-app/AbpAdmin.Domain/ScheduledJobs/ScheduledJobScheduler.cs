using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.DataScopes;
using AbpAdmin.RealTime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;
using Quartz.Impl.Matchers;
using Volo.Abp;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace AbpAdmin.ScheduledJobs;

public class ScheduledJobScheduler : DomainService, IScheduledJobScheduler
{
    private readonly IDynamicBackgroundWorkerManager _dynamicWorkerManager;
    private readonly IAbpDistributedLock _distributedLock;

    public ScheduledJobScheduler(
        IDynamicBackgroundWorkerManager dynamicWorkerManager,
        IAbpDistributedLock distributedLock)
    {
        _dynamicWorkerManager = dynamicWorkerManager;
        _distributedLock = distributedLock;
    }

    public virtual async Task ScheduleAsync(ScheduledJob job, CancellationToken cancellationToken = default)
    {
        if (_dynamicWorkerManager is not ISupportsCronScheduling)
        {
            throw new AbpException(
                $"当前的 {_dynamicWorkerManager.GetType().Name} 不支持 cron 调度。" +
                $"请确认 AbpBackgroundWorkersQuartzModule 已加入 DependsOn。");
        }

        var jobId = job.Id;

        await _dynamicWorkerManager.AddAsync(
            WorkerName(jobId),
            new DynamicBackgroundWorkerSchedule { CronExpression = job.CronExpression },
            async (context, ct) => await RunAsync(jobId, context.ServiceProvider, ct),
            cancellationToken);
    }

    public virtual async Task UnscheduleAsync(Guid scheduledJobId, CancellationToken cancellationToken = default)
    {
        await _dynamicWorkerManager.RemoveAsync(WorkerName(scheduledJobId), cancellationToken);
    }

    public virtual async Task TriggerAsync(Guid scheduledJobId, CancellationToken cancellationToken = default)
    {
        var scheduler = LazyServiceProvider.GetRequiredService<IScheduler>();
        await scheduler.TriggerJob(new JobKey(QuartzKeyName(scheduledJobId)), cancellationToken);
    }

    public virtual async Task ScheduleAllAsync(CancellationToken cancellationToken = default)
    {
        var unitOfWorkManager = LazyServiceProvider.GetRequiredService<IUnitOfWorkManager>();
        var dataFilter = LazyServiceProvider.GetRequiredService<IDataFilter>();
        var repository = LazyServiceProvider.GetRequiredService<IRepository<ScheduledJob, Guid>>();

        List<ScheduledJob> jobs;
        using (dataFilter.Disable<IMultiTenant>())
        using (var uow = unitOfWorkManager.Begin(requiresNew: true, isTransactional: false))
        {
            jobs = await repository.GetListAsync(cancellationToken: cancellationToken);
            await uow.CompleteAsync(cancellationToken);
        }

        jobs.RemoveAll(job => !HostOnlyScheduledJobTypes.IsAllowed(job.TenantId, job.JobType));
        foreach (var job in jobs.Where(x => x.IsEnabled))
        {
            await ScheduleAsync(job, cancellationToken);
        }

        var existingIds = jobs.Select(x => x.Id).ToHashSet();
        var scheduler = LazyServiceProvider.GetRequiredService<IScheduler>();
        var jobKeys = await scheduler.GetJobKeys(
            GroupMatcher<JobKey>.GroupEquals(JobKey.DefaultGroup), cancellationToken);

        foreach (var jobKey in jobKeys)
        {
            if (!jobKey.Name.StartsWith(QuartzKeyPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (!Guid.TryParse(jobKey.Name[QuartzKeyPrefix.Length..], out var orphanId) ||
                existingIds.Contains(orphanId))
            {
                continue;
            }

            Logger.LogInformation(
                "Removing Quartz job {JobKey}: no eligible scheduled job configuration.", jobKey);
            await _dynamicWorkerManager.RemoveAsync(WorkerName(orphanId), cancellationToken);
        }
    }

    public const string WorkerNamePrefix = "ScheduledJob:";

    private static string WorkerName(Guid scheduledJobId) => $"{WorkerNamePrefix}{scheduledJobId:N}";

    private const string QuartzKeyPrefix = "DynamicWorker:" + WorkerNamePrefix;

    private static string QuartzKeyName(Guid scheduledJobId) => $"DynamicWorker:{WorkerName(scheduledJobId)}";

    public Task RunOnceAsync(Guid scheduledJobId, IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => RunAsync(scheduledJobId, serviceProvider, cancellationToken);

    private async Task RunAsync(Guid scheduledJobId, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var currentTenant = serviceProvider.GetRequiredService<ICurrentTenant>();
        var handlers = serviceProvider.GetServices<IScheduledJobHandler>();
        var logger = serviceProvider.GetRequiredService<ILogger<ScheduledJobScheduler>>();

        logger.LogDebug("Scheduled job {JobId} executing in scope {ScopeId}.",
            scheduledJobId, serviceProvider.GetHashCode());

        var job = await LoadJobConfigAsync(serviceProvider, scheduledJobId, cancellationToken);

        if (job is null || !job.IsEnabled || !HostOnlyScheduledJobTypes.IsAllowed(job.TenantId, job.JobType))
        {
            await UnscheduleAsync(scheduledJobId, cancellationToken);
            return;
        }

        await using var handle = await _distributedLock.TryAcquireAsync(
            WorkerName(scheduledJobId), TimeSpan.Zero, cancellationToken);

        if (handle is null)
        {
            logger.LogInformation(
                "Scheduled job {JobId} is still running, skipping this trigger.", scheduledJobId);
            await NotifyTriggererAsync(serviceProvider,
                await TryConsumeTriggeredByAsync(serviceProvider, scheduledJobId, cancellationToken),
                scheduledJobId, job.Name, success: false,
                message: "上一次执行仍在进行，本次手动触发已跳过",
                cancellationToken);
            return;
        }

        var triggeredByUserId = await TryConsumeTriggeredByAsync(serviceProvider, scheduledJobId, cancellationToken);

        using (currentTenant.Change(job.TenantId))
        {
            var handler = handlers.FirstOrDefault(h => h.JobType == job.JobType);
            if (handler is null)
            {
                var notFoundMessage = $"未找到 JobType 为 {job.JobType} 的 handler";
                await RecordAsync(serviceProvider, job, success: false, notFoundMessage);
                await NotifyTriggererAsync(serviceProvider, triggeredByUserId,
                    job.Id, job.Name, success: false, message: notFoundMessage, cancellationToken);
                return;
            }

            var (success, message, elapsedMs) =
                await ExecuteHandlerAsync(serviceProvider, job, handler, cancellationToken);

            await RecordAsync(serviceProvider, job, success, message, elapsedMs);

            await WriteBackNextRunTimeAsync(serviceProvider, job, cancellationToken);

            await NotifyTriggererAsync(serviceProvider, triggeredByUserId,
                job.Id, job.Name, success, message, cancellationToken);
        }
    }

    private static async Task NotifyTriggererAsync(
        IServiceProvider serviceProvider,
        Guid? triggeredByUserId,
        Guid scheduledJobId,
        string jobName,
        bool success,
        string? message,
        CancellationToken cancellationToken)
    {
        if (!triggeredByUserId.HasValue)
        {
            return;
        }

        var realTimeNotifier = serviceProvider.GetRequiredService<IRealTimeNotifier>();
        await realTimeNotifier.NotifyUserAsync(triggeredByUserId.Value, new RealTimeMessage
        {
            Name = RealTimeMessageNames.JobCompleted,
            Payload = new
            {
                scheduledJobId,
                jobName,
                success,
                message
            },
        }, cancellationToken);
    }

    private static async Task<ScheduledJob?> LoadJobConfigAsync(
        IServiceProvider serviceProvider, Guid scheduledJobId, CancellationToken cancellationToken)
    {
        var repository = serviceProvider.GetRequiredService<IRepository<ScheduledJob, Guid>>();
        var unitOfWorkManager = serviceProvider.GetRequiredService<IUnitOfWorkManager>();
        var dataFilter = serviceProvider.GetRequiredService<IDataFilter>();

        ScheduledJob? job;
        using (dataFilter.Disable<IMultiTenant>())
        using (var readUow = unitOfWorkManager.Begin(requiresNew: true, isTransactional: false))
        {
            job = await repository.FindAsync(scheduledJobId, cancellationToken: cancellationToken);
            await readUow.CompleteAsync(cancellationToken);
        }

        return job;
    }

    private static async Task<Guid?> TryConsumeTriggeredByAsync(
        IServiceProvider serviceProvider, Guid scheduledJobId, CancellationToken cancellationToken)
    {
        var triggerCache = serviceProvider.GetRequiredService<IDistributedCache<string>>();
        var triggerCacheKey = TriggeredByCacheKey(scheduledJobId);
        var triggeredByRaw = await triggerCache.GetAsync(triggerCacheKey, token: cancellationToken);
        if (triggeredByRaw is not null)
        {
            await triggerCache.RemoveAsync(triggerCacheKey, token: cancellationToken);
        }

        return Guid.TryParse(triggeredByRaw, out var triggeredByGuid) ? triggeredByGuid : null;
    }

    private static async Task<(bool Success, string? Message, long ElapsedMs)> ExecuteHandlerAsync(
        IServiceProvider serviceProvider, ScheduledJob job, IScheduledJobHandler handler,
        CancellationToken cancellationToken)
    {
        var unitOfWorkManager = serviceProvider.GetRequiredService<IUnitOfWorkManager>();
        var dataFilter = serviceProvider.GetRequiredService<IDataFilter>();
        var logger = serviceProvider.GetRequiredService<ILogger<ScheduledJobScheduler>>();

        var stopwatch = Stopwatch.StartNew();
        bool success;
        string? message;
        try
        {
            using (var uow = unitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
            {
                using (dataFilter.Disable<IDataScopeEnabled>())
                {
                    await handler.ExecuteAsync(new ScheduledJobContext
                    {
                        ScheduledJobId = job.Id,
                        TenantId = job.TenantId,
                        JobType = job.JobType,
                        Payload = job.Payload,
                        CancellationToken = cancellationToken,
                    });
                }

                await uow.CompleteAsync(cancellationToken);
            }

            success = true;
            message = null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                "Scheduled job {JobId} was cancelled before completion; no failure record will be written.",
                job.Id);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogException(ex);
            success = false;
            message = ex.Message.Truncate(ScheduledJobConsts.MaxMessageLength);
        }

        return (success, message, stopwatch.ElapsedMilliseconds);
    }

    private async Task WriteBackNextRunTimeAsync(
        IServiceProvider serviceProvider, ScheduledJob job, CancellationToken cancellationToken)
    {
        var scheduler = serviceProvider.GetRequiredService<IScheduler>();
        var trigger = await scheduler.GetTrigger(new TriggerKey(QuartzKeyName(job.Id)), cancellationToken);
        var nextRunTime = trigger?.GetNextFireTimeUtc()?.UtcDateTime;

        var jobRepository = serviceProvider.GetRequiredService<IRepository<ScheduledJob, Guid>>();
        var unitOfWorkManager = serviceProvider.GetRequiredService<IUnitOfWorkManager>();

        using (var uow = unitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
        {
            var fresh = await jobRepository.FindAsync(job.Id, cancellationToken: cancellationToken);
            if (fresh is null)
            {
                serviceProvider.GetRequiredService<ILogger<ScheduledJobScheduler>>().LogDebug(
                    "Scheduled job {JobId} no longer exists, skipping NextRunTime write-back.", job.Id);
                return;
            }

            fresh.SetNextRunTime(nextRunTime);
            await jobRepository.UpdateAsync(fresh, cancellationToken: cancellationToken);
            await uow.CompleteAsync(cancellationToken);
        }
    }

    private static async Task RecordAsync(
        IServiceProvider serviceProvider, ScheduledJob job, bool success,
        string? message = null, long durationMs = 0)
    {
        var executionRepository = serviceProvider
            .GetRequiredService<IRepository<ScheduledJobExecution, Guid>>();
        var jobRepository = serviceProvider.GetRequiredService<IRepository<ScheduledJob, Guid>>();
        var unitOfWorkManager = serviceProvider.GetRequiredService<IUnitOfWorkManager>();
        var logger = serviceProvider.GetRequiredService<ILogger<ScheduledJobScheduler>>();
        var guidGenerator = serviceProvider.GetRequiredService<IGuidGenerator>();
        var clock = serviceProvider.GetRequiredService<IClock>();

        using (var uow = unitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
        {
            var now = clock.Now;

            await executionRepository.InsertAsync(new ScheduledJobExecution(
                guidGenerator.Create(),
                job.TenantId,
                job.Id,
                startTime: now.AddMilliseconds(-durationMs),
                endTime: now,
                success,
                message,
                durationMs,
                creationTime: now));

            var fresh = await jobRepository.FindAsync(job.Id);
            if (fresh is not null)
            {
                fresh.RecordExecution(now, success, message);
                await jobRepository.UpdateAsync(fresh);
            }
            else
            {
                logger.LogDebug(
                    "Scheduled job {JobId} no longer exists, execution recorded without LastRun update.",
                    job.Id);
            }

            await uow.CompleteAsync();
        }
    }

    public static string TriggeredByCacheKey(Guid scheduledJobId) => $"ScheduledJob:Trigger:{scheduledJobId:N}";
}
