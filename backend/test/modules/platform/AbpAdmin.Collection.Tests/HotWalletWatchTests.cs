using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Chain;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Collection.Services;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Collection;

public class HotWalletWatchTests : CollectionTestBase
{
    private const string Wallet = "0xhot00000000000000000000000000000000000f1";
    private const string User1 = "0xuser000000000000000000000000000000000001";

    [Fact]
    public async Task First_Run_Writes_Baseline_Without_Backscan()
    {
        var (network, usdt) = await SeedChainAsync();
        var gateway = new FakeChainGateway(head: 500);
        gateway.Logs[usdt.ContractAddress] = new()
        {
            Log("0xold", Wallet, User1, "1000000000000000000", 100),
        };

        await Manager().RunRoundAsync(network, gateway, 15, CancellationToken.None);

        var states = await ReadStatesAsync();
        states.Count.ShouldBe(1);
        states[0].LastScannedBlock.ShouldBe(500 - 15);
        (await CountTxnsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Classifies_Matched_Anomaly_And_ExternalIn_Then_Idempotent_On_Rescan()
    {
        var (network, usdt) = await SeedChainAsync();
        var gateway = new FakeChainGateway(head: 500);
        var manager = Manager();
        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);

        var withdrawId = await InsertWithdrawWithHashAsync("0xaaa", network.Name);
        gateway.Head = 520;
        gateway.Logs[usdt.ContractAddress] = new()
        {
            Log("0xaaa", Wallet, User1, "9960000000000000000", 490),
            Log("0xbbb", Wallet, User1, "5000000000000000000", 491),
            Log("0xccc", User1, Wallet, "20000000000000000000", 492),
        };

        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);

        var txns = await ReadTxnsAsync();
        txns.Count.ShouldBe(3);
        var matched = txns.Single(t => t.TxHash == "0xaaa");
        matched.Status.ShouldBe(HotWalletTxnStatus.Matched);
        matched.Direction.ShouldBe(HotWalletDirection.Out);
        matched.MatchedWithdrawId.ShouldBe(withdrawId);
        matched.Amount.ShouldBe(9.96m);

        var anomaly = txns.Single(t => t.TxHash == "0xbbb");
        anomaly.Status.ShouldBe(HotWalletTxnStatus.Anomaly);
        anomaly.MatchedWithdrawId.ShouldBeNull();

        var externalIn = txns.Single(t => t.TxHash == "0xccc");
        externalIn.Status.ShouldBe(HotWalletTxnStatus.ExternalIn);
        externalIn.Direction.ShouldBe(HotWalletDirection.In);

        var pushed = Fakes.FakeChainPushNotifier.Instance.HotWallet
            .Where(e => e.TxHash == "0xbbb").ToList();
        pushed.Count.ShouldBe(1);
        pushed[0].Symbol.ShouldBe("USDT");
        pushed[0].Direction.ShouldBe("Out");
        Fakes.FakeChainPushNotifier.Instance.HotWallet.Count.ShouldBe(1);

        (await ReadStatesAsync())[0].LastError.ShouldBeNull();
        (await ReadStatesAsync())[0].LastScannedBlock.ShouldBe(505);

        gateway.Head = 540;
        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);
        (await ReadTxnsAsync()).Count.ShouldBe(3);
        Fakes.FakeChainPushNotifier.Instance.HotWallet.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Overrun_Halves_Window_And_Converges()
    {
        var (network, usdt) = await SeedChainAsync();
        var gateway = new FakeChainGateway(head: 500);
        var manager = Manager();
        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);

        gateway.Head = 520;
        gateway.TruncateThreshold = 2;
        gateway.Logs[usdt.ContractAddress] = new()
        {
            Log("0xaaa", Wallet, User1, "1000000000000000000", 490),
            Log("0xbbb", Wallet, User1, "1000000000000000000", 494),
        };

        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);

        var txns = await ReadTxnsAsync();
        txns.Count.ShouldBe(2);
        txns.All(t => t.Status == HotWalletTxnStatus.Anomaly).ShouldBeTrue();
        (await ReadStatesAsync())[0].LastScannedBlock.ShouldBe(505);
        (await ReadStatesAsync())[0].LastError.ShouldBeNull();
    }

    [Fact]
    public async Task Single_Block_Overrun_Alerts_Skips_Block_And_Advances()
    {
        var (network, usdt) = await SeedChainAsync();
        var gateway = new FakeChainGateway(head: 500);
        var manager = Manager();
        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);

        gateway.Head = 520;
        gateway.TruncateThreshold = 2;
        gateway.Logs[usdt.ContractAddress] = new()
        {
            Log("0xaaa", Wallet, User1, "1000000000000000000", 490),
            Log("0xbbb", Wallet, User1, "1000000000000000000", 490),
            Log("0xccc", Wallet, User1, "1000000000000000000", 495),
        };

        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);

        var txns = await ReadTxnsAsync();
        txns.Count.ShouldBe(1);
        txns.Single().TxHash.ShouldBe("0xccc");
        var state = (await ReadStatesAsync())[0];
        state.LastScannedBlock.ShouldBe(505);
        state.LastError.ShouldNotBeNull();
        state.LastError.ShouldContain("490");
    }

    [Fact]
    public async Task One_Token_Failure_Does_Not_Block_The_Other()
    {
        var (network, usdt) = await SeedChainAsync();
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetCollectionDbAsync();
            await dbContext.Tokens.AddAsync(new ColToken(Guid.NewGuid())
            {
                NetworkId = network.Id,
                Symbol = "USDC",
                ContractAddress = "0xusdc",
                Decimals = 18,
                MinDeposit = "10",
                IsEnabled = true,
                CreationTime = DateTime.UtcNow,
            });
            await dbContext.SaveChangesAsync();
            await uow.CompleteAsync();
        }

        var gateway = new FakeChainGateway(head: 500);
        var manager = Manager();
        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);

        gateway.Head = 520;
        gateway.ThrowOnContract = "0xusdc";
        gateway.Logs[usdt.ContractAddress] = new()
        {
            Log("0xaaa", Wallet, User1, "1000000000000000000", 490),
        };

        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);

        (await ReadTxnsAsync()).Count.ShouldBe(1);
        var states = await ReadStatesAsync();
        states.Count.ShouldBe(2);
        states.Single(s => s.Symbol == "USDT").LastScannedBlock.ShouldBe(505);
        states.Single(s => s.Symbol == "USDC").LastScannedBlock.ShouldBe(485);
    }

    [Fact]
    public async Task No_Wallet_Configured_Skips_Round_Entirely()
    {
        var (network, usdt) = await SeedChainAsync(withWallet: false);
        var gateway = new FakeChainGateway(head: 500);
        gateway.Logs[usdt.ContractAddress] = new()
        {
            Log("0xaaa", Wallet, User1, "1000000000000000000", 490),
        };

        await Manager().RunRoundAsync(network, gateway, 15, CancellationToken.None);

        (await ReadStatesAsync()).Count.ShouldBe(0);
        (await CountTxnsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Ack_CAS_And_Status_Gate()
    {
        var (network, usdt) = await SeedChainAsync();
        var anomalyId = await InsertTxnAsync(network.Id, usdt.Id, "0xbbb", HotWalletTxnStatus.Anomaly);
        var inId = await InsertTxnAsync(network.Id, usdt.Id, "0xccc", HotWalletTxnStatus.ExternalIn);

        var admin = GetRequiredService<CollectionWithdrawAdminAppService>();
        await admin.AckHotWalletTxnAsync(anomalyId, "已核实：运营手动转出");

        var acked = await WithUnitOfWorkAsync(async () =>
            await (await GetCollectionDbAsync()).HotWalletTxns.AsNoTracking().SingleAsync(t => t.Id == anomalyId));
        acked.Status.ShouldBe(HotWalletTxnStatus.Acked);
        acked.AckedBy.ShouldNotBeNullOrWhiteSpace();
        acked.AckedAt.ShouldNotBeNull();
        acked.AckNote.ShouldBe("已核实：运营手动转出");

        (await Should.ThrowAsync<BusinessException>(() => admin.AckHotWalletTxnAsync(anomalyId)))
            .Code!.ShouldContain("HotWalletTxnNotAckable");
        (await Should.ThrowAsync<BusinessException>(() => admin.AckHotWalletTxnAsync(inId)))
            .Code!.ShouldContain("HotWalletTxnNotAckable");
        (await Should.ThrowAsync<BusinessException>(() => admin.AckHotWalletTxnAsync(Guid.NewGuid())))
            .Code!.ShouldContain("HotWalletTxnNotFound");
    }

    [Fact]
    public async Task Page_Overlap_Duplicates_Are_Deduped_In_Batch()
    {
        var (network, usdt) = await SeedChainAsync();
        var gateway = new FakeChainGateway(head: 500) { PageSizeOverlap = true };
        var manager = Manager();
        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);

        gateway.Head = 520;
        gateway.Logs[usdt.ContractAddress] = new()
        {
            Log("0xaaa", Wallet, User1, "1000000000000000000", 490),
            Log("0xbbb", Wallet, User1, "1000000000000000000", 491),
        };

        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);

        var txns = await ReadTxnsAsync();
        txns.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Skip_Error_Is_Cleared_By_Next_Clean_Round()
    {
        var (network, usdt) = await SeedChainAsync();
        var gateway = new FakeChainGateway(head: 500);
        var manager = Manager();
        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);

        gateway.Head = 520;
        gateway.TruncateThreshold = 2;
        gateway.Logs[usdt.ContractAddress] = new()
        {
            Log("0xaaa", Wallet, User1, "1000000000000000000", 490),
            Log("0xbbb", Wallet, User1, "1000000000000000000", 490),
        };
        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);
        (await ReadStatesAsync())[0].LastError.ShouldNotBeNull();

        gateway.TruncateThreshold = int.MaxValue;
        gateway.Logs[usdt.ContractAddress] = new();
        gateway.Head = 540;
        await manager.RunRoundAsync(network, gateway, 15, CancellationToken.None);
        (await ReadStatesAsync())[0].LastError.ShouldBeNull();
    }

    [Fact]
    public async Task Ack_Note_Length_Is_Enforced_Server_Side()
    {
        var (network, usdt) = await SeedChainAsync();
        var anomalyId = await InsertTxnAsync(network.Id, usdt.Id, "0xerr", HotWalletTxnStatus.Anomaly);

        var admin = GetRequiredService<CollectionWithdrawAdminAppService>();
        var ex = await Should.ThrowAsync<BusinessException>(() =>
            admin.AckHotWalletTxnAsync(anomalyId, new string('长', 600)));
        ex.Code!.ShouldContain("HotWalletTxnNotAckable");
    }

    private HotWalletWatchManager Manager() => GetRequiredService<HotWalletWatchManager>();

    private static TokenTransferLog Log(string hash, string from, string to, string raw, long block) =>
        new(hash, 0, from, to, raw, block);

    private Task<(ColNetwork Network, ColToken Usdt)> SeedChainAsync(bool withWallet = true) =>
        SeedUsdtNetworkAsync(() => new ColNetwork(Guid.NewGuid())
        {
            Name = "BSC-HW-" + Guid.NewGuid().ToString("N")[..8],
            ChainId = 97,
            NodeLogResultCap = 100,
            CreationTime = DateTime.UtcNow,
            WithdrawVaultAddress = withWallet ? Wallet : null,
        });

    private async Task<Guid> InsertWithdrawWithHashAsync(string txHash, string networkName)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var order = new ColWithdrawOrder(Guid.NewGuid())
        {
            UserId = Guid.NewGuid(),
            Currency = CollectionCurrency.Usdt,
            NetworkName = networkName,
            ToAddress = User1,
            Amount = 10m,
            Fee = 0.04m,
            ActualAmount = 9.96m,
            FeeRate = 0.004m,
            Status = WithdrawStatus.Completed,
            TxHash = txHash,
            NonceUsed = 7,
            CompleteTime = DateTime.UtcNow,
            StatusChangedAt = DateTime.UtcNow,
            CreationTime = DateTime.UtcNow,
        };
        await dbContext.WithdrawOrders.AddAsync(order);
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
        return order.Id;
    }

    private async Task<Guid> InsertTxnAsync(
        Guid networkId, Guid tokenId, string hash, HotWalletTxnStatus status)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var txn = new ColHotWalletTxn(Guid.NewGuid())
        {
            NetworkId = networkId,
            TokenId = tokenId,
            Symbol = "USDT",
            TxHash = hash,
            LogIndex = 0,
            From = Wallet,
            To = User1,
            Direction = status == HotWalletTxnStatus.ExternalIn
                ? HotWalletDirection.In
                : HotWalletDirection.Out,
            RawAmount = "1000000000000000000",
            Amount = 1m,
            BlockNumber = 490,
            Status = status,
            CreationTime = DateTime.UtcNow,
        };
        await dbContext.HotWalletTxns.AddAsync(txn);
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
        return txn.Id;
    }

    private Task<List<ColHotWalletWatchState>> ReadStatesAsync() =>
        WithUnitOfWorkAsync(async () => await (await GetCollectionDbAsync()).HotWalletWatchStates.AsNoTracking().ToListAsync());

    private Task<List<ColHotWalletTxn>> ReadTxnsAsync() =>
        WithUnitOfWorkAsync(async () => await (await GetCollectionDbAsync()).HotWalletTxns.AsNoTracking().ToListAsync());

    private Task<int> CountTxnsAsync() =>
        WithUnitOfWorkAsync(async () => await (await GetCollectionDbAsync()).HotWalletTxns.AsNoTracking().CountAsync());
}
