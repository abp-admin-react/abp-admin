using System;
using System.Threading.Tasks;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Collection.Services;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Collection;

public class SweepRetryAdminTests : CollectionTestBase
{
    [Fact]
    public async Task Retry_Pulls_Failed_Task_Back_To_Queued_Clears_FailReason()
    {
        var (network, usdt) = await SeedMinimalChainAsync();
        var taskId = await InsertSweepTaskAsync(network.Id, usdt.Id, SweepTaskStatus.Failed,
            failReason: "打油金额 0.02 BNB 超过上限 0.005（gas 价格异常？）", retryable: true);

        var admin = GetRequiredService<CollectionNetworkAdminAppService>();
        await admin.RetrySweepTaskAsync(taskId);

        var task = await WithUnitOfWorkAsync(async () =>
            await (await GetCollectionDbAsync()).SweepTasks.AsNoTracking().SingleAsync(t => t.Id == taskId));
        task.Status.ShouldBe(SweepTaskStatus.Queued);
        task.Retryable.ShouldBeFalse();
        task.FailReason.ShouldBeNull();

        await Should.ThrowAsync<BusinessException>(() => admin.RetrySweepTaskAsync(taskId));
    }

    [Fact]
    public async Task Retry_Rejects_NonFailed_And_Missing()
    {
        var (network, usdt) = await SeedMinimalChainAsync();
        var sweepingId = await InsertSweepTaskAsync(network.Id, usdt.Id, SweepTaskStatus.Sweeping);

        var admin = GetRequiredService<CollectionNetworkAdminAppService>();
        (await Should.ThrowAsync<BusinessException>(() => admin.RetrySweepTaskAsync(sweepingId)))
            .Code!.ShouldContain("SweepTaskNotRetryable");
        (await Should.ThrowAsync<BusinessException>(() => admin.RetrySweepTaskAsync(Guid.NewGuid())))
            .Code!.ShouldContain("SweepTaskNotFound");
    }

    [Fact]
    public async Task GetStatus_Returns_Deposit_Policy_Fields()
    {
        await SeedMinimalChainAsync();
        var admin = GetRequiredService<CollectionNetworkAdminAppService>();
        await admin.SetDepositPolicyAsync(0.001m, 12345m);

        var status = await admin.GetStatusAsync();
        status.DepositFeeRate.ShouldBe(0.001m);
        status.AutoCreditMaxAmount.ShouldBe("12345");
    }

    private Task<(ColNetwork Network, ColToken Usdt)> SeedMinimalChainAsync() =>
        SeedUsdtNetworkAsync(() => new ColNetwork(Guid.NewGuid())
        {
            Name = "BSC-RETRY-" + Guid.NewGuid().ToString("N")[..8],
            ChainId = 97,
            NodeLogResultCap = 100,
            DepositFeeRate = 0m,
            AutoCreditMaxAmount = 5000m,
            CreationTime = DateTime.UtcNow,
        });

    private async Task<Guid> InsertSweepTaskAsync(
        Guid networkId, Guid tokenId, SweepTaskStatus status,
        string? failReason = null, bool retryable = false)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var task = new ColSweepTask(Guid.NewGuid())
        {
            NetworkId = networkId,
            TokenId = tokenId,
            UserId = Guid.NewGuid(),
            AddressId = Guid.NewGuid(),
            Address = "0x" + Guid.NewGuid().ToString("N").PadRight(40, '0'),
            AddressIndex = 2,
            Amount = 25m,
            Status = status,
            Retryable = retryable,
            FailReason = failReason,
            StatusChangedAt = DateTime.UtcNow,
            CreationTime = DateTime.UtcNow,
        };
        await dbContext.SweepTasks.AddAsync(task);
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
        return task.Id;
    }
}
