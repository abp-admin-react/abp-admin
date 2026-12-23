using AbpAdmin.Grids;
using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Notifications;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.BackgroundJobs;

[Authorize(AbpAdminPermissions.BackgroundJobs.Default)]
public class BackgroundJobAppService : AbpAdminAppService, IBackgroundJobAppService
{
    private readonly IRepository<BackgroundJobRecord, Guid> _jobRepository;

    public BackgroundJobAppService(IRepository<BackgroundJobRecord, Guid> jobRepository)
    {
        _jobRepository = jobRepository;
    }

    public virtual async Task<PagedResultDto<BackgroundJobDto>> QueryAsync(GridQueryInput input)
    {
        var rows = await _jobRepository.GetQueryableAsync();
        var grid = new GridQueryDefinition<BackgroundJobRecord>()
            .SearchableField("jobName", x => x.JobName)
            .Field("isAbandoned", x => x.IsAbandoned)
            .Field("tryCount", x => x.TryCount)
            .Field("nextTryTime", x => x.NextTryTime)
            .Field("creationTime", x => x.CreationTime)
            .Field("completionTime", x => x.CompletionTime);
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "creationTime", true, x => x.Id,
            x => Map(x));
        return new PagedResultDto<BackgroundJobDto>(page.TotalCount, page.Items);
    }

    public virtual async Task<PagedResultDto<BackgroundJobDto>> GetListAsync(GetBackgroundJobListInput input)
    {
        var queryable = await _jobRepository.GetQueryableAsync();
        var query = queryable
            .WhereIf(!input.JobName.IsNullOrWhiteSpace(), x => x.JobName.Contains(input.JobName!))
            .WhereIf(input.IsAbandoned.HasValue, x => x.IsAbandoned == input.IsAbandoned)
            .WhereIf(input.HasCompleted == true, x => x.CompletionTime != null)
            .WhereIf(input.HasCompleted == false, x => x.CompletionTime == null);

        var count = await AsyncExecuter.CountAsync(query);
        var items = await AsyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.CreationTime)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        return new PagedResultDto<BackgroundJobDto>(count, items.Select(Map).ToList());
    }

    public virtual async Task<BackgroundJobDto> GetAsync(Guid id)
    {
        var job = await _jobRepository.GetAsync(id);
        return Map(job);
    }

    [Authorize(AbpAdminPermissions.BackgroundJobs.Delete)]
    public virtual async Task DeleteAsync(Guid id)
    {
        await _jobRepository.DeleteAsync(id);
    }

    [Authorize(AbpAdminPermissions.BackgroundJobs.Abandon)]
    public virtual async Task AbandonAsync(Guid id)
    {
        var job = await _jobRepository.GetAsync(id);
        job.IsAbandoned = true;
        await _jobRepository.UpdateAsync(job);

        if (job.JobName == BackgroundJobNameAttribute.GetName(typeof(BroadcastNotificationJobArgs)) &&
            TryParseBroadcastArgs(job.JobArgs) is { } parsed)
        {
            var broadcastRepository = LazyServiceProvider.LazyGetRequiredService<IRepository<Notifications.NotificationBroadcast, Guid>>();
            var dataFilter = LazyServiceProvider.LazyGetRequiredService<IDataFilter>();
            using (dataFilter.Disable<IMultiTenant>())
            {
                var broadcast = await broadcastRepository.FindAsync(parsed.BroadcastId);
                if (broadcast is { State: Notifications.NotificationBroadcastStates.Pending or Notifications.NotificationBroadcastStates.Running })
                {
                    broadcast.Cancel();
                    await broadcastRepository.UpdateAsync(broadcast, autoSave: true);
                }
            }
        }
    }

    private static BroadcastNotificationJobArgs? TryParseBroadcastArgs(string args)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<BroadcastNotificationJobArgs>(
                args, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    [Authorize(AbpAdminPermissions.BackgroundJobs.Retry)]
    public virtual async Task RetryAsync(Guid id)
    {
        var job = await _jobRepository.GetAsync(id);
        job.IsAbandoned = false;
        job.TryCount = 0;
        job.CompletionTime = null;
        job.NextTryTime = Clock.Now;
        await _jobRepository.UpdateAsync(job);
    }

    private static BackgroundJobDto Map(BackgroundJobRecord job)
    {
        return new BackgroundJobDto
        {
            Id = job.Id,
            ApplicationName = job.ApplicationName,
            JobName = job.JobName,
            JobArgs = job.JobArgs,
            TryCount = job.TryCount,
            CreationTime = job.CreationTime,
            NextTryTime = job.NextTryTime,
            LastTryTime = job.LastTryTime,
            IsAbandoned = job.IsAbandoned,
            CompletionTime = job.CompletionTime,
            Priority = (byte)job.Priority
        };
    }
}
