using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Caching;
using Volo.Abp.Domain.Repositories;
using AbpAdmin.OperationLogs;

namespace AbpAdmin.ScheduledJobs;

/// <summary>管理周期性调度配置。</summary>
[Authorize(AbpAdminPermissions.ScheduledJobs.Default)]
public class ScheduledJobAppService : AbpAdminAppService, IScheduledJobAppService
{
    private readonly IRepository<ScheduledJob, Guid> _jobRepository;
    private readonly IRepository<ScheduledJobExecution, Guid> _executionRepository;
    private readonly IScheduledJobScheduler _scheduler;
    private readonly IEnumerable<IScheduledJobHandler> _handlers;
    private readonly IDistributedCache<string> _triggerCache;

    public ScheduledJobAppService(
        IRepository<ScheduledJob, Guid> jobRepository,
        IRepository<ScheduledJobExecution, Guid> executionRepository,
        IScheduledJobScheduler scheduler,
        IEnumerable<IScheduledJobHandler> handlers,
        IDistributedCache<string> triggerCache)
    {
        _jobRepository = jobRepository;
        _executionRepository = executionRepository;
        _scheduler = scheduler;
        _handlers = handlers;
        _triggerCache = triggerCache;
    }

    public virtual async Task<PagedResultDto<ScheduledJobDto>> QueryAsync(GridQueryInput input)
    {
        var rows = (await _jobRepository.GetQueryableAsync())
            .WhereIf(CurrentTenant.Id != null, x => !HostOnlyScheduledJobTypes.All.Contains(x.JobType));
        var grid = new GridQueryDefinition<ScheduledJob>()
            .SearchableField("name", x => x.Name)
            .SearchableField("description", x => x.Description)
            .SearchableField("jobType", x => x.JobType)
            .SearchableField("cronExpression", x => x.CronExpression)
            .Field("isEnabled", x => x.IsEnabled)
            .Field("lastRunTime", x => x.LastRunTime)
            .Field("lastRunSuccess", x => x.LastRunSuccess)
            .Field("nextRunTime", x => x.NextRunTime)
            .Field("creationTime", x => x.CreationTime);
        var keyword = input.Keyword?.Trim();
        if (!string.IsNullOrEmpty(keyword))
        {
            foreach (var handler in _handlers)
            {
                var title = L[handler.DisplayNameKey].Value;
                if (title.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    grid.KeywordOnly(x => x.Name == x.JobType && x.JobType == handler.JobType ? title : null);
            }
        }
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "creationTime", true, x => x.Id,
            x => Map(x));
        return new PagedResultDto<ScheduledJobDto>(page.TotalCount, page.Items);
    }

    public virtual async Task<PagedResultDto<ScheduledJobDto>> GetListAsync(GetScheduledJobsInput input)
    {
        var queryable = await _jobRepository.GetQueryableAsync();
        var query = queryable
            .WhereIf(CurrentTenant.Id != null, x => !HostOnlyScheduledJobTypes.All.Contains(x.JobType))
            .WhereIf(!input.Name.IsNullOrWhiteSpace(), x => x.Name.Contains(input.Name!))
            .WhereIf(!input.JobType.IsNullOrWhiteSpace(), x => x.JobType == input.JobType)
            .WhereIf(input.IsEnabled.HasValue, x => x.IsEnabled == input.IsEnabled);

        var count = await AsyncExecuter.CountAsync(query);
        var items = await AsyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.CreationTime)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        return new PagedResultDto<ScheduledJobDto>(count, items.Select(Map).ToList());
    }

    public virtual async Task<ScheduledJobDto> GetAsync(Guid id)
    {
        var job = await _jobRepository.GetAsync(id);
        return Map(job);
    }

    [Authorize(AbpAdminPermissions.ScheduledJobs.Create)]
    public virtual async Task<ScheduledJobDto> CreateAsync(CreateScheduledJobDto input)
    {
        ValidateCronExpression(input.CronExpression);
        EnsureJobTypeKnown(input.JobType);
        EnsureJobTypeAllowedForCurrentSide(input.JobType);
        await EnsureNameUniqueAsync(input.Name);

        var job = new ScheduledJob(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.Name,
            input.JobType,
            input.CronExpression,
            input.Description,
            input.IsEnabled)
        {
            Payload = input.Payload
        };

        await _jobRepository.InsertAsync(job);

        if (job.IsEnabled)
        {
            ScheduleOnUowCompleted(job);
        }

        return Map(job);
    }

    [Authorize(AbpAdminPermissions.ScheduledJobs.Update)]
    public virtual async Task<ScheduledJobDto> UpdateAsync(Guid id, UpdateScheduledJobDto input)
    {
        ValidateCronExpression(input.CronExpression);

        var job = await _jobRepository.GetAsync(id);
        EnsureJobTypeAllowedForCurrentSide(job.JobType);
        if (!string.Equals(job.Name, input.Name, StringComparison.Ordinal))
        {
            await EnsureNameUniqueAsync(input.Name);
        }

        job.SetName(input.Name);
        job.SetCronExpression(input.CronExpression);
        job.Description = input.Description;
        job.Payload = input.Payload;

        await _jobRepository.UpdateAsync(job);

        if (job.IsEnabled)
        {
            ScheduleOnUowCompleted(job);
        }

        return Map(job);
    }

    [Authorize(AbpAdminPermissions.ScheduledJobs.Delete)]
    public virtual async Task DeleteAsync(Guid id)
    {
        var job = await _jobRepository.GetAsync(id);
        EnsureJobTypeAllowedForCurrentSide(job.JobType);
        await _jobRepository.DeleteAsync(id);

        UnscheduleOnUowCompleted(id);
    }

    [Authorize(AbpAdminPermissions.ScheduledJobs.Update)]
    [OperationLog("定时作业", "启停", BizNo = "{{id}}", Success = "将定时作业 {{scheduledJob(id)}} 的启用状态改为{{isEnabled}}")]
    public virtual async Task<ScheduledJobDto> SetEnabledAsync(Guid id, bool isEnabled)
    {
        var job = await _jobRepository.GetAsync(id);

        EnsureJobTypeAllowedForCurrentSide(job.JobType);

        if (isEnabled)
        {
            job.Enable();
        }
        else
        {
            job.Disable();
        }

        await _jobRepository.UpdateAsync(job);

        if (isEnabled)
        {
            ScheduleOnUowCompleted(job);
        }
        else
        {
            UnscheduleOnUowCompleted(id);
        }

        return Map(job);
    }

    [Authorize(AbpAdminPermissions.ScheduledJobs.Trigger)]
    [OperationLog("定时作业", "手动触发", BizNo = "{{id}}", Success = "手动触发了定时作业 {{scheduledJob(id)}}")]
    public virtual async Task TriggerAsync(Guid id)
    {
        var job = await _jobRepository.GetAsync(id);
        if (!job.IsEnabled)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.ScheduledJobs.ScheduledJobDisabled);
        }

        EnsureJobTypeAllowedForCurrentSide(job.JobType);

        if (CurrentUser.Id.HasValue)
        {
            using (CurrentTenant.Change(null))
            {
                await _triggerCache.SetAsync(
                    ScheduledJobScheduler.TriggeredByCacheKey(id),
                    CurrentUser.Id.Value.ToString(),
                    new DistributedCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
                    });
            }
        }

        await _scheduler.TriggerAsync(id);
    }

    public virtual async Task<PagedResultDto<ScheduledJobExecutionDto>> QueryExecutionsAsync(Guid id, GridQueryInput input)
    {
        var rows = (await _executionRepository.GetQueryableAsync()).Where(x => x.ScheduledJobId == id);
        var grid = new GridQueryDefinition<ScheduledJobExecution>()
            .Field("startTime", x => x.StartTime)
            .Field("success", x => x.Success)
            .Field("durationMs", x => x.DurationMs)
            .SearchableField("message", x => x.Message);
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "startTime", true, x => x.Id,
            x => MapExecution(x));
        return new PagedResultDto<ScheduledJobExecutionDto>(page.TotalCount, page.Items);
    }

    public virtual async Task<PagedResultDto<ScheduledJobExecutionDto>> GetExecutionsAsync(
        Guid id, PagedAndSortedResultRequestDto input)
    {
        var queryable = await _executionRepository.GetQueryableAsync();
        var query = queryable.Where(x => x.ScheduledJobId == id);

        var count = await AsyncExecuter.CountAsync(query);
        var items = await AsyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.StartTime)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        return new PagedResultDto<ScheduledJobExecutionDto>(count, items.Select(MapExecution).ToList());
    }

    public virtual Task<ListResultDto<ScheduledJobTypeDto>> GetJobTypesAsync()
    {
        var items = _handlers
            .Where(h => HostOnlyScheduledJobTypes.IsAllowed(CurrentTenant.Id, h.JobType))
            .Select(h => new ScheduledJobTypeDto
            {
                JobType = h.JobType,
                DisplayName = L[h.DisplayNameKey]
            })
            .OrderBy(x => x.JobType)
            .ToList();

        return Task.FromResult(new ListResultDto<ScheduledJobTypeDto>(items));
    }

    public virtual Task<CronPreviewDto> PreviewCronAsync(string cronExpression)
    {
        try
        {
            if (!IsCronExpressionValid(cronExpression))
            {
                return Task.FromResult(InvalidCronPreview(cronExpression));
            }

            var expression = new Quartz.CronExpression(cronExpression);
            var next = new List<DateTime>(CronPreviewCount);
            var cursor = DateTimeOffset.UtcNow;
            for (var i = 0; i < CronPreviewCount; i++)
            {
                var fireTime = expression.GetNextValidTimeAfter(cursor);
                if (!fireTime.HasValue)
                {
                    break;
                }

                next.Add(fireTime.Value.UtcDateTime);
                cursor = fireTime.Value;
            }

            return Task.FromResult(new CronPreviewDto
            {
                IsValid = true,
                NextFireTimes = next.ToArray()
            });
        }
        catch (Exception)
        {
            return Task.FromResult(InvalidCronPreview(cronExpression));
        }
    }

    private CronPreviewDto InvalidCronPreview(string cronExpression)
    {
        var message = L[AbpAdminDomainErrorCodes.ScheduledJobs.InvalidCronExpression];
        return new CronPreviewDto
        {
            IsValid = false,
            ErrorMessage = message.Value.Replace("{Expression}", cronExpression)
        };
    }

    private const int CronPreviewCount = 5;

    private void ScheduleOnUowCompleted(ScheduledJob job) =>
        UnitOfWorkManager.Current?.OnCompleted(async () =>
        {
            try
            {
                await _scheduler.ScheduleAsync(job);
            }
            catch (Exception e)
            {
                Logger.LogWarning(e,
                    "UoW 已提交，但把定时作业 {JobId} 注册到调度器失败：作业配置已保存，下次 Update/SetEnabled 或重启时会重新注册",
                    job.Id);
            }
        });

    private void UnscheduleOnUowCompleted(Guid id) =>
        UnitOfWorkManager.Current?.OnCompleted(async () =>
        {
            try
            {
                await _scheduler.UnscheduleAsync(id);
            }
            catch (Exception e)
            {
                Logger.LogWarning(e,
                    "UoW 已提交，但从调度器注销定时作业 {JobId} 失败：作业可能仍会被触发一次（数据库配置已删）",
                    id);
            }
        });

    private void EnsureJobTypeAllowedForCurrentSide(string jobType)
    {
        if (!HostOnlyScheduledJobTypes.IsAllowed(CurrentTenant.Id, jobType))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.HostSideOnly)
                .WithData("JobType", jobType);
        }
    }

    private void EnsureJobTypeKnown(string jobType)
    {
        if (!_handlers.Any(h => h.JobType == jobType))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.ScheduledJobs.UnknownJobType)
                .WithData("JobType", jobType);
        }
    }

    private async Task EnsureNameUniqueAsync(string name)
    {
        var queryable = await _jobRepository.GetQueryableAsync();
        if (await AsyncExecuter.AnyAsync(queryable.Where(x => x.Name == name)))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.ScheduledJobs.ScheduledJobNameAlreadyExists)
                .WithData("Name", name);
        }
    }

    private static void ValidateCronExpression(string cronExpression)
    {
        if (!IsCronExpressionValid(cronExpression))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.ScheduledJobs.InvalidCronExpression)
                .WithData("Expression", cronExpression);
        }
    }

    private static bool IsCronExpressionValid(string cronExpression)
    {
        try
        {
            return Quartz.CronExpression.IsValidExpression(cronExpression);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private ScheduledJobDto Map(ScheduledJob job)
    {
        var handler = job.Name == job.JobType ? _handlers.FirstOrDefault(h => h.JobType == job.JobType) : null;
        return new ScheduledJobDto
        {
            Id = job.Id,
            Name = job.Name,
            DisplayName = handler == null ? job.Name : L[handler.DisplayNameKey].Value,
            JobType = job.JobType,
            CronExpression = job.CronExpression,
            IsEnabled = job.IsEnabled,
            Description = job.Description,
            Payload = job.Payload,
            LastRunTime = job.LastRunTime,
            LastRunSuccess = job.LastRunSuccess,
            LastRunMessage = job.LastRunMessage,
            NextRunTime = job.NextRunTime
        };
    }

    private static ScheduledJobExecutionDto MapExecution(ScheduledJobExecution execution)
    {
        return new ScheduledJobExecutionDto
        {
            Id = execution.Id,
            ScheduledJobId = execution.ScheduledJobId,
            StartTime = execution.StartTime,
            EndTime = execution.EndTime,
            Success = execution.Success,
            Message = execution.Message,
            DurationMs = execution.DurationMs,
            CreationTime = execution.CreationTime
        };
    }
}
