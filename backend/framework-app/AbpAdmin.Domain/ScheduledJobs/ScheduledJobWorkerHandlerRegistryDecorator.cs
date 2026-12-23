using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.BackgroundWorkers;

namespace AbpAdmin.ScheduledJobs;

// 外部约束：Quartz 在集群共享作业，ABP 只在进程内保存委托。修改风险：节点未按作业 ID 恢复本地处理器会静默丢弃触发。
public class ScheduledJobWorkerHandlerRegistryDecorator : IDynamicBackgroundWorkerHandlerRegistry
{
    private readonly DynamicBackgroundWorkerHandlerRegistry _inner;

    public ScheduledJobWorkerHandlerRegistryDecorator(DynamicBackgroundWorkerHandlerRegistry inner)
    {
        _inner = inner;
    }

    public DynamicBackgroundWorkerHandler? Get(string workerName)
    {
        var handler = _inner.Get(workerName);
        if (handler != null)
        {
            return handler;
        }

        if (workerName != null &&
            workerName.StartsWith(ScheduledJobScheduler.WorkerNamePrefix, StringComparison.Ordinal) &&
            Guid.TryParseExact(
                workerName.AsSpan(ScheduledJobScheduler.WorkerNamePrefix.Length),
                "N",
                out var scheduledJobId))
        {
            return (context, cancellationToken) => context.ServiceProvider
                .GetRequiredService<IScheduledJobScheduler>()
                .RunOnceAsync(scheduledJobId, context.ServiceProvider, cancellationToken);
        }

        return null;
    }

    public void Register(string workerName, DynamicBackgroundWorkerHandler handler)
        => _inner.Register(workerName, handler);

    public bool Unregister(string workerName) => _inner.Unregister(workerName);

    public bool IsRegistered(string workerName) => _inner.IsRegistered(workerName);

    public IReadOnlyCollection<string> GetAllNames() => _inner.GetAllNames();

    public void Clear() => _inner.Clear();
}
