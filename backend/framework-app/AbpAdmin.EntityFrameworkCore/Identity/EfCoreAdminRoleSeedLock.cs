using System.Threading.Tasks;
using AbpAdmin.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Threading;

namespace AbpAdmin.Identity;

public sealed class EfCoreAdminRoleSeedLock(
    IDbContextProvider<AbpAdminDbContext> provider, ICurrentTenant tenant, ICancellationTokenProvider cancellation)
    : IAdminRoleSeedLock, ITransientDependency
{
    public async Task AcquireAsync()
    {
        var db = await provider.GetDbContextAsync();
        await db.Database.AcquireAdvisoryLockAsync(
            $"abp-admin:admin-role:{tenant.Id?.ToString("N") ?? "host"}",
            "Administrator initialization requires an active transaction.",
            cancellation.Token);
    }
}
