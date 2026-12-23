using System;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Menus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications;

public class TenantCopyTimeoutDistributedLock : IAbpDistributedLock
{
    public string? LastTimedOutKey { get; private set; }

    public Task<IAbpDistributedLockHandle?> TryAcquireAsync(
        string name,
        TimeSpan timeout = default,
        CancellationToken cancellationToken = default)
    {
        if (name.StartsWith("AbpAdmin:Menu:TenantCopy:", StringComparison.Ordinal))
        {
            LastTimedOutKey = name;
            return Task.FromResult<IAbpDistributedLockHandle?>(null);
        }

        return Task.FromResult<IAbpDistributedLockHandle?>(new TestHandle());
    }

    private sealed class TestHandle : IAbpDistributedLockHandle
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

[DependsOn(typeof(AbpAdminEntityFrameworkCoreTestModule))]
public class MenuLazyCopyLockTimeoutTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.Replace(
            ServiceDescriptor.Singleton<IAbpDistributedLock, TenantCopyTimeoutDistributedLock>());
    }
}

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreMenuLazyCopyLockTimeoutTests : AbpAdminApplicationTestBase<MenuLazyCopyLockTimeoutTestModule>
{
    [Fact]
    public async Task EnsureTenantMenusAsync_With_Lock_Timeout_Should_Commit_Independently_And_Idempotently()
    {
        var menuManager = GetRequiredService<MenuManager>();
        var menuRepository = GetRequiredService<IRepository<Menu, Guid>>();
        var currentTenant = GetRequiredService<ICurrentTenant>();

        await WithUnitOfWorkAsync(() => menuManager.SeedHostTemplateAsync());

        var tenant = await GetRequiredService<Volo.Abp.TenantManagement.ITenantManager>().CreateAsync("copy-timeout");
        await WithUnitOfWorkAsync(() => GetRequiredService<Volo.Abp.TenantManagement.ITenantRepository>().InsertAsync(tenant));
        var tenantId = tenant.Id;
        using (currentTenant.Change(tenantId))
        {
            using (var caller = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true))
            {
                await menuManager.EnsureTenantMenusAsync(tenantId);
                await caller.RollbackAsync();
            }
            var count = await WithUnitOfWorkAsync(() => menuRepository.GetCountAsync());
            count.ShouldBeGreaterThan(0);
            ((TenantCopyTimeoutDistributedLock)GetRequiredService<IAbpDistributedLock>()).LastTimedOutKey
                .ShouldBe(MenuManager.CopyLockKey(tenantId));

            await WithUnitOfWorkAsync(() => menuManager.EnsureTenantMenusAsync(tenantId));
            (await WithUnitOfWorkAsync(() => menuRepository.GetCountAsync())).ShouldBe(count);
        }
    }
}
