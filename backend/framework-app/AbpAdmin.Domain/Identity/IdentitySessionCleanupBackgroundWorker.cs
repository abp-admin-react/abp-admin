using System;
using System.Threading.Tasks;
using AbpAdmin.Settings;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Settings;
using Volo.Abp.Threading;

namespace AbpAdmin.Identity;

public class IdentitySessionCleanupBackgroundWorker : AsyncPeriodicBackgroundWorkerBase
{
    public IdentitySessionCleanupBackgroundWorker(
        AbpAsyncTimer timer,
        IServiceScopeFactory serviceScopeFactory)
        : base(timer, serviceScopeFactory)
    {
        Timer.Period = (int)TimeSpan.FromHours(1).TotalMilliseconds;
    }

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        var settingProvider = workerContext.ServiceProvider.GetRequiredService<ISettingProvider>();
        var days = await settingProvider.GetAsync(AbpAdminSettings.Account.SessionCleanupInactiveDays, 30);
        if (days <= 0)
        {
            return;
        }

        var manager = workerContext.ServiceProvider.GetRequiredService<IdentitySessionManager>();
        await manager.CleanupInactiveAsync(TimeSpan.FromDays(days));
    }
}
