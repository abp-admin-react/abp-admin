using System.Threading.Tasks;
using AbpAdmin.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Threading;

namespace AbpAdmin.Menus;

public sealed class EfCoreMenuTreeWriteLock(
    IDbContextProvider<AbpAdminDbContext> provider, ICurrentTenant tenant, ICancellationTokenProvider cancellation)
    : IMenuTreeWriteLock, ITransientDependency
{
    public async Task AcquireAsync()
    {
        var db = await provider.GetDbContextAsync();
        await db.Database.AcquireAdvisoryLockAsync(
            $"abp-admin:menu-tree:{tenant.Id?.ToString("N") ?? "host"}",
            "Menu structure changes require an active transaction.",
            cancellation.Token);
    }
}
