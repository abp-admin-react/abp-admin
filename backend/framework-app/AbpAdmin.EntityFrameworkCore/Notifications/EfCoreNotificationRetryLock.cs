using System;
using System.Threading.Tasks;
using AbpAdmin.EntityFrameworkCore;
using EasyAbp.NotificationService.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Threading;

namespace AbpAdmin.Notifications;

/// <summary>使用通知模块自己的连接，避免单独配置连接串后在另一个库上加锁。</summary>
public sealed class EfCoreNotificationRetryLock(
    IDbContextProvider<INotificationServiceDbContext> provider, ICurrentTenant tenant, ICancellationTokenProvider cancellation)
    : INotificationRetryLock, ITransientDependency
{
    public async Task AcquireAsync(Guid rootId)
    {
        var db = await provider.GetDbContextAsync();
        await db.Database.AcquireAdvisoryLockAsync(
            $"abp-admin:notification-retry:{tenant.Id?.ToString("N") ?? "host"}:{rootId:N}",
            "Retrying a notification requires an active transaction.",
            cancellation.Token);
    }
}
