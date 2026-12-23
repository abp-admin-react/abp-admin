using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Chain;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.DistributedLocking;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Settings;
using Volo.Abp.Uow;

namespace AbpAdmin.Collection.Withdrawals;

public class WithdrawBroadcastWorker : CollectionChainWorkerBase
{
    public WithdrawBroadcastWorker(
        IAbpDistributedLock distributedLock,
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        CollectionChainWorkerOptions options,
        ILogger<WithdrawBroadcastWorker> logger)
        : base(distributedLock, scopeFactory, configuration,
            TimeSpan.FromSeconds(WithdrawDefaults.BroadcastIntervalSeconds),
            TimeSpan.FromSeconds(options.WithdrawRoundBudgetSeconds),
            logger)
    {
    }

    protected override string LockKey => CollectionConsts.WithdrawBroadcastLockKey;

    protected override int? GetRoundBudgetSeconds(ChainRuntimeSettingsDto? runtime) => runtime?.WithdrawRoundBudgetSeconds;

    internal string LockKeyExposeForTest() => LockKey;

    protected override async Task<WorkerRoundPlan> GetRoundPlanAsync(IServiceProvider scopedServices)
    {
        var settings = scopedServices.GetRequiredService<ISettingProvider>();
        return WorkerRoundPlan.Create(
            await settings.IsTrueAsync(CollectionSettings.Withdraw.Enabled),
            TimeSpan.FromSeconds(await settings.GetIntAsync(
                CollectionSettings.Withdraw.BroadcastIntervalSeconds, WithdrawDefaults.BroadcastIntervalSeconds)));
    }

    protected override async Task RunRoundAsync(IServiceProvider scopedServices, CancellationToken ct)
    {
        var dbContextProvider = scopedServices.GetRequiredService<IDbContextProvider<CollectionDbContext>>();
        var factory = scopedServices.GetRequiredService<ChainGatewayFactory>();
        var manager = scopedServices.GetRequiredService<WithdrawBroadcastManager>();
        var uowManager = scopedServices.GetRequiredService<IUnitOfWorkManager>();
        var settings = scopedServices.GetRequiredService<ISettingProvider>();

        using var uow = uowManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await dbContextProvider.GetDbContextAsync();
        var network = await WithdrawGuard.NetworkQuery(dbContext).AsNoTracking().FirstOrDefaultAsync(ct);
        if (network == null)
        {
            return;
        }

        var gateway = await CreateGatewayAsync(factory, dbContext, network, Logger);
        await uow.CompleteAsync();
        if (gateway == null)
        {
            return;
        }

        var autoApproveBatch = await settings.GetIntAsync(
            CollectionSettings.Withdraw.AutoApproveBatchSize, WithdrawDefaults.AutoApproveBatchSize);
        var broadcastBatch = await settings.GetIntAsync(
            CollectionSettings.Withdraw.BroadcastBatchSize, WithdrawDefaults.BroadcastBatchSize);
        await manager.RunRoundAsync(network, gateway, autoApproveBatch, broadcastBatch, ct);
    }
}
