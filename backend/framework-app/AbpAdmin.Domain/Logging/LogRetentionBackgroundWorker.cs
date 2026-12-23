using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Threading;

namespace AbpAdmin.Logging;

public class LogRetentionBackgroundWorker : AsyncPeriodicBackgroundWorkerBase
{
    public LogRetentionBackgroundWorker(
        AbpAsyncTimer timer,
        IServiceScopeFactory serviceScopeFactory)
        : base(timer, serviceScopeFactory)
    {
        Timer.Period = (int)TimeSpan.FromHours(24).TotalMilliseconds;
    }

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        var options = workerContext.ServiceProvider
            .GetRequiredService<IOptions<LogRetentionOptions>>().Value;
        if (options.OperationLogRetentionDays <= 0 && options.AuditLogRetentionDays <= 0)
        {
            return;
        }

        var removed = await workerContext.ServiceProvider
            .GetRequiredService<LogRetentionCleaner>()
            .CleanAsync(options, workerContext.CancellationToken);

        if (removed > 0)
        {
            Logger.LogInformation("日志保留期清理完成，共删除 {Removed} 行（操作日志/审计日志）", removed);
        }
    }
}
