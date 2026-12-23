using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Chain;
using AbpAdmin.Collection.Ledger;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Collection.Services;
using AbpAdmin.Collection.Settings;
using AbpAdmin.Ledger.Data;
using AbpAdmin.Ledger.Integration.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Collection;

public class ChainAcceptanceTests : CollectionTestBase, IDisposable
{
    private static readonly Guid User1 = Guid.Parse("66666666-6666-6666-6666-666666666666");

    private static Guid NewUser() => Guid.NewGuid();
    private static readonly Guid User2 = Guid.Parse("69696969-6969-6969-6969-696969696969");

    private static string WatchAddress => "0x" + Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..8];

    private async Task SetNetworkDepositPolicyAsync(Guid networkId, decimal feeRate, decimal autoMax)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        await dbContext.Networks.Where(n => n.Id == networkId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.DepositFeeRate, feeRate)
                .SetProperty(n => n.AutoCreditMaxAmount, autoMax));
        await uow.CompleteAsync();
    }

    private async Task<(ColNetwork Network, ColToken Usdt, ColToken Usdc)> SeedChainAsync(bool scanRan = false)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var encryptor = GetRequiredService<Volo.Abp.Security.Encryption.IStringEncryptionService>();
        var mnemonicCipher = HdKeyService.Protect(
            "test test test test test test test test test test test test", "test-master-key", encryptor);
        var network = new ColNetwork(TestGuid.Next())
        {
            Name = "BSC-TEST-" + Guid.NewGuid().ToString("N")[..8],
            ChainId = 97,
            NodeLogResultCap = 100,
            AutoCreditMaxAmount = 5000m,
            RpcCipher = "x",
            MnemonicCipher = mnemonicCipher,
            CreationTime = TestClock.Now,
        };
        await dbContext.Networks.AddAsync(network);
        var usdt = new ColToken(TestGuid.Next())
        {
            NetworkId = network.Id, Symbol = "USDT", ContractAddress = "0xusdt",
            Decimals = 18, MinDeposit = "10", IsEnabled = true,
            LastScannedBlock = scanRan ? 100 : null,
            CreationTime = TestClock.Now,
        };
        var usdc = new ColToken(TestGuid.Next())
        {
            NetworkId = network.Id, Symbol = "USDC", ContractAddress = "0xusdc",
            Decimals = 18, MinDeposit = "10", IsEnabled = true,
            LastScannedBlock = scanRan ? 100 : null,
            CreationTime = TestClock.Now,
        };
        await dbContext.Tokens.AddRangeAsync(usdt, usdc);
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
        return (network, usdt, usdc);
    }

    private async Task<Guid> SeedWatchedAddressAsync(CollectionDbContext dbContext, Guid networkId, string address)
    {
        var existing = await dbContext.DepositAddresses
            .FirstOrDefaultAsync(a => a.NetworkId == networkId && a.Address == address);
        if (existing != null)
        {
            return existing.Id;
        }

        var entity = new ColDepositAddress(TestGuid.Next())
        {
            UserId = User1, NetworkId = networkId, Address = address,
            AddressIndex = Random.Shared.Next(2, 1000), CreationTime = TestClock.Now,
        };
        await dbContext.DepositAddresses.AddAsync(entity);
        await dbContext.SaveChangesAsync();
        return entity.Id;
    }

    private DepositScanManager NewScanManager()
    {
        return GetRequiredService<DepositScanManager>();
    }

    private SweepManager NewSweepManager()
    {
        return GetRequiredService<SweepManager>().WithMasterKey("test-master-key");
    }

    [Fact]
    public async Task Below_Min_And_Precision_Overflow_Leave_Queryable_Deposit_Orders()
    {
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        var gateway = new FakeChainGateway(head: 500);
        gateway.Logs["0xusdt"] = new List<TokenTransferLog>
        {
            new("0xlow", 0, "0xfrom", watched, "5000000000000000000", 130),
            new("0xbig", 1, "0xfrom", watched, new string('9', 30), 130),
            new("0xok", 2, "0xfrom", watched, "15000000000000000000", 130),
        };

                    await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
            await NewScanManager().RunTokenRoundAsync(
                network, usdt, gateway, confirmations: 12, blockRange: 50, scanBehindBlocks: 2000,
                TimeSpan.FromMinutes(10), 0.9m, CancellationToken.None);

        var orders = await ReadOrdersAsync(usdt.Id);
        orders.Count.ShouldBe(3);
        orders.Single(o => o.TxHash == "0xlow").Status.ShouldBe(DepositOrderStatus.SkippedBelowMinDeposit);
        var overflow = orders.Single(o => o.TxHash == "0xbig");
        overflow.Status.ShouldBe(DepositOrderStatus.PrecisionOverflow);
        overflow.Amount.ShouldBeNull();
        overflow.RawAmount.ShouldBe(new string('9', 30));
        var ok = orders.Single(o => o.TxHash == "0xok");
        ok.Status.ShouldBe(DepositOrderStatus.Confirmed);
        ok.SweepTaskId.ShouldNotBeNull();
    }

    [Fact]
    public async Task Truncated_Log_Response_Does_Not_Advance_Cursor()
    {
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        var gateway = new FakeChainGateway(head: 500);
        gateway.TruncateThreshold = 0;
        gateway.Logs["0xusdt"] = Enumerable.Range(0, 12)
            .Select(i => new TokenTransferLog($"0xt{i}", i, "0xfrom", watched, "1", 130)).ToList();

        await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        await NewScanManager().RunTokenRoundAsync(
            network, usdt, gateway, 12, blockRange: 50, scanBehindBlocks: 2000,
            TimeSpan.FromMinutes(10), 0.9m, CancellationToken.None);

        var current = await ReadTokenAsync(usdt.Id);
        current.LastScannedBlock.ShouldBe(101L);
        (await ReadOrdersAsync(usdt.Id)).Count.ShouldBe(0);
    }

    [Fact]
    public async Task One_Token_Failing_Does_Not_Block_The_Other()
    {
        var watched = WatchAddress;
        var (network, usdt, usdc) = await SeedChainAsync(scanRan: true);
        var gateway = new FakeChainGateway(head: 500);
        gateway.ThrowOnContract = "0xusdt";
        gateway.Logs["0xusdc"] = new List<TokenTransferLog>();

        var scanManager = NewScanManager();
        foreach (var token in new[] { usdt, usdc })
        {
            try
            {
                                    await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
                    await scanManager.RunTokenRoundAsync(
                        network, token, gateway, 12, 50, 2000, TimeSpan.FromMinutes(10), 0.9m, CancellationToken.None);
            }
            catch (ChainRpcException)
            {
            }
        }

        (await ReadTokenAsync(usdc.Id)).LastScannedBlock.ShouldNotBeNull();
        (await ReadTokenAsync(usdt.Id)).LastScannedBlock.ShouldBe(100L);
    }

    [Fact]
    public async Task Unswept_Deposits_Do_Not_Add_Balance()
    {
        var unUser = NewUser();
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        var manager = NewSweepManager();

        usdt.VaultAddress = null;
        var orderId = await SeedOrderAsync(network.Id, usdt, watched, 20m, userId: unUser);

        await NewScanManager().RunTokenRoundAsync(
            network, usdt, new FakeChainGateway(head: 500), 12, 50, 2000,
            TimeSpan.FromMinutes(10), 0.9m, CancellationToken.None);
        await manager.RunTokenRoundAsync(network, usdt, new FakeChainGateway(head: 500),
            12, null, 0.005m, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m,
            CancellationToken.None);

        var balances = await (await DbAsync()).Balances
            .Where(b => b.UserId == unUser).ToListAsync();
        balances.ShouldBeEmpty();
        var order = await ReadOrderAsync(orderId);
        order.Status.ShouldBe(DepositOrderStatus.Confirmed);
        order.SweepTaskId.ShouldNotBeNull();
    }

    [Fact]
    public async Task Same_Address_Two_Currencies_Never_Broadcast_Simultaneously()
    {
        var watched = WatchAddress;
        var (network, usdt, usdc) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        usdc.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500);
        gateway.SeedTokenBalance(usdt, watched, 20m);
        gateway.SeedTokenBalance(usdc, watched, 30m);
        gateway.HasReceipt = true;

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId);
        await SeedOrderAsync(network.Id, usdc, watched, 30m, addressId);

        var scanManager = NewScanManager();
        await scanManager.RunTokenRoundAsync(network, usdt, gateway, 12, 50, 2000,
            TimeSpan.FromMinutes(10), 0.9m, CancellationToken.None);
        await scanManager.RunTokenRoundAsync(network, usdc, gateway, 12, 50, 2000,
            TimeSpan.FromMinutes(10), 0.9m, CancellationToken.None);

        var manager = NewSweepManager();
        var manager2 = NewSweepManager();
        await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        await manager2.RunTokenRoundAsync(network, usdc, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);

        var tasks = (await DbAsync()).SweepTasks.Where(t => t.NetworkId == network.Id).ToList();
        tasks.Count.ShouldBe(2);
        tasks.Single(t => t.TokenId == usdt.Id).Status.ShouldNotBe(SweepTaskStatus.Queued);
        tasks.Single(t => t.TokenId == usdc.Id).Status.ShouldBe(SweepTaskStatus.Queued);
    }

    [Fact]
    public async Task Same_Address_Same_Currency_Queued_Tasks_Merge()
    {
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500);

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId);
        await SeedOrderAsync(network.Id, usdt, watched, 30m, addressId);

        await NewScanManager().RunTokenRoundAsync(network, usdt, gateway, 0, 50, 2000,
            TimeSpan.FromMinutes(10), 0.9m, CancellationToken.None);
        await NewScanManager().RunTokenRoundAsync(network, usdt, gateway, 0, 50, 2000,
            TimeSpan.FromMinutes(10), 0.9m, CancellationToken.None);

        var tasks = (await DbAsync()).SweepTasks.Where(t => t.TokenId == usdt.Id).ToList();
        tasks.Count.ShouldBe(1);
        tasks.Single().Amount.ShouldBe(0m);
    }

    [Fact]
    public async Task Round_Limit_Tails_Are_Not_Credited_And_Relink_Later()
    {
        var tailUser = NewUser();
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500)
        {
            HasReceipt = true,
            ReceiptConfirmationsMet = true,
            SimulatedSweepSender = watched,
        };
        gateway.SeedTokenBalance(usdt, watched, 50m);

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderIdA = await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId, status: DepositOrderStatus.Confirmed, userId: tailUser);
        var orderIdB = await SeedOrderAsync(network.Id, usdt, watched, 30m, addressId, status: DepositOrderStatus.Confirmed, userId: tailUser);
        var taskId = Guid.NewGuid();
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetCollectionDbAsync();
            await dbContext.SweepTasks.AddAsync(new ColSweepTask(taskId)
            {
                NetworkId = network.Id, TokenId = usdt.Id, UserId = tailUser, AddressId = addressId,
                Address = watched,
                AddressIndex = 2, Amount = 50m,
                Status = SweepTaskStatus.Queued, StatusChangedAt = DateTime.Now, CreationTime = DateTime.Now,
            });
            await dbContext.DepositOrders
                .Where(o => o.Id == orderIdA || o.Id == orderIdB)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.SweepTaskId, (Guid?)taskId));
            await dbContext.SaveChangesAsync();
            await uow.CompleteAsync();
        }

        var manager = NewSweepManager();
        for (var rd = 0; rd < 6; rd++)
            await manager.RunTokenRoundAsync(network, usdt, gateway, 12, 25m, 0.005m,
                TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);

        var db = await DbAsync();
        var a = await ReadOrderAsync(orderIdA);
        var b = await ReadOrderAsync(orderIdB);
        a.Status.ShouldBe(DepositOrderStatus.Swept);
        b.Status.ShouldBe(DepositOrderStatus.Confirmed);
        b.SweepTaskId.ShouldBeNull();
        (await db.Balances.Where(x => x.UserId == tailUser).SumAsync(x => x.Balance)).ShouldBe(20m);
    }

    [Fact]
    public async Task Manually_Released_Tail_Is_Enqueued_Again_Above_Automatic_Limit()
    {
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        await SetNetworkDepositPolicyAsync(network.Id, 0m, 25m);
        usdt.VaultAddress = "0x" + new string('a', 40);
        var watched = WatchAddress;
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var first = await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId, status: DepositOrderStatus.Confirmed);
        var tail = await SeedOrderAsync(network.Id, usdt, watched, 100m, addressId, status: DepositOrderStatus.Confirmed);
        var gateway = new FakeChainGateway(head: 500);
        gateway.SeedTokenBalance(usdt, watched, 120m);
        var scanner = NewScanManager();
        await scanner.RunTokenRoundAsync(network, usdt, gateway, 12, 50, 1440,
            TimeSpan.FromMinutes(1440), 0.9m, CancellationToken.None);
        await GetRequiredService<CollectionNetworkAdminAppService>().ApproveLargeDepositAsync(tail);
        var originalTask = (await ReadOrderAsync(first)).SweepTaskId;
        (await ReadOrderAsync(tail)).SweepTaskId.ShouldBe(originalTask);

        await NewSweepManager().RunTokenRoundAsync(network, usdt, gateway, 12, 25m, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        var detached = await ReadOrderAsync(tail);
        detached.SweepTaskId.ShouldBeNull();
        detached.ManuallyReleased.ShouldBeTrue();

        await scanner.RunTokenRoundAsync(network, usdt, gateway, 12, 50, 1440,
            TimeSpan.FromMinutes(1440), 0.9m, CancellationToken.None);
        var linked = await ReadOrderAsync(tail);
        linked.SweepTaskId.ShouldNotBeNull();
        linked.SweepTaskId.ShouldNotBe(originalTask);
        (await DbAsync()).SweepTasks.Count(t => t.AddressId == addressId).ShouldBe(2);
    }

    [Fact]
    public async Task Broadcast_Self_Heal_Recovers_Crash_Window_Orders()
    {
        var healUser = NewUser();
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500)
        {
            HasReceipt = true,
            ReceiptConfirmationsMet = true,
            SimulatedSweepSender = watched,
        };
        gateway.SeedTokenBalance(usdt, watched, 50m);

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId, userId: healUser);
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetCollectionDbAsync();
            var taskId = Guid.NewGuid();
            await dbContext.SweepTasks.AddAsync(new ColSweepTask(taskId)
            {
                NetworkId = network.Id, TokenId = usdt.Id, UserId = healUser, AddressId = addressId,
                Address = watched,
                AddressIndex = 2, Amount = 20m,
                Status = SweepTaskStatus.Fueling, StatusChangedAt = DateTime.Now, CreationTime = DateTime.Now,
            });
            await dbContext.DepositOrders
                .Where(o => o.Id == orderId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.Status, DepositOrderStatus.Sweeping)
                    .SetProperty(o => o.SweepTaskId, taskId));
            await dbContext.SaveChangesAsync();
            await uow.CompleteAsync();
        }

        var manager = NewSweepManager();
        for (var rd = 0; rd < 5; rd++)
            await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
                TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);

        var db = await DbAsync();
        (await db.Balances.SingleAsync(b => b.UserId == healUser)).Balance.ShouldBe(20m);
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Swept);
    }

    [Fact]
    public async Task Zero_Linked_Sweeping_Task_Refuses_Blind_Broadcast()
    {
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500);

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetCollectionDbAsync();
            await dbContext.SweepTasks.AddAsync(new ColSweepTask(Guid.NewGuid())
            {
                NetworkId = network.Id, TokenId = usdt.Id, UserId = User1, AddressId = addressId,
                Address = "0x" + Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..8],
                AddressIndex = 2, Amount = 20m,
                Status = SweepTaskStatus.Sweeping, StatusChangedAt = DateTime.Now, CreationTime = DateTime.Now,
            });
            await dbContext.SaveChangesAsync();
            await uow.CompleteAsync();
        }

        await NewSweepManager().RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);

        var task = (await DbAsync()).SweepTasks.Single(t => t.AddressId == addressId);
        task.Status.ShouldBe(SweepTaskStatus.Failed);
        task.Retryable.ShouldBeFalse();
        task.FailReason.ShouldNotBeNull();
        task.FailReason.ShouldContain("拒绝广播");
        gateway.BroadcastCount.ShouldBe(0);
    }

    [Fact]
    public async Task First_Open_Seeds_Cursor_Even_With_Watched_Addresses()
    {
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: false);
        var gateway = new FakeChainGateway(head: 500);
        gateway.Logs["0xusdt"] = new List<TokenTransferLog>
        {
            new("0xpre-open", 0, "0xfrom", watched, "1000000000000000000", 130),
        };
        await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);

        await NewScanManager().RunTokenRoundAsync(network, usdt, gateway, 12, 50, 2000,
            TimeSpan.FromMinutes(10), 0.9m, CancellationToken.None);

        var token = await ReadTokenAsync(usdt.Id);
        token.LastScannedBlock.ShouldBe(488L);
        (await ReadOrdersAsync(usdt.Id)).Count.ShouldBe(0);
    }

    [Theory]
    [InlineData(CollectionCurrency.Usdt)]
    [InlineData(CollectionCurrency.Usdc)]
    public async Task Vault_Audit_Writes_Row_On_Shortfall(CollectionCurrency currency)
    {
        var (network, usdt, usdc) = await SeedChainAsync(scanRan: true);
        var token = currency == CollectionCurrency.Usdt ? usdt : usdc;
        token.Symbol = token.Symbol.ToLowerInvariant();
        token.VaultAddress = "0x" + new string('a', 40);
        var gateway = new FakeChainGateway(head: 500);
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetCollectionDbAsync();
            await dbContext.Balances.AddAsync(new ColBalance(Guid.NewGuid())
            {
                UserId = User2, Currency = currency, Balance = 16m, Frozen = 4m,
            });
            await dbContext.SaveChangesAsync();
            await uow.CompleteAsync();
        }

        var manager = GetRequiredService<VaultAuditManager>();
        await manager.RunAsync(network, token, gateway, CancellationToken.None);

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetCollectionDbAsync();
            var row = await dbContext.VaultChecks.AsNoTracking().SingleAsync(v => v.TokenId == token.Id);
            row.VaultBalance.ShouldBe(0m);
            row.UserTotal.ShouldBe(20m);
            row.Difference.ShouldBe(-20m);
            row.ReconciliationStatus.ShouldBe(VaultReconciliationStatus.Shortfall);
            row.ReconciledDifference.ShouldBe(-20m);
            var pushed = Fakes.FakeChainPushNotifier.Instance.VaultChecks.Single();
            pushed.CheckId.ShouldBe(row.Id);
            pushed.Symbol.ShouldBe(row.Symbol);
            pushed.VaultBalance.ShouldBe("0");
            pushed.UserTotal.ShouldBe("20");
            pushed.Difference.ShouldBe("-20");
            pushed.ReconciliationStatus.ShouldBe("Shortfall");
            pushed.ReconciledDifference.ShouldBe("-20");
            await uow.CompleteAsync();
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 5)]
    [InlineData(true, 0)]
    [InlineData(true, 5)]
    public async Task Vault_Audit_Reconciles_Confirmed_Deposit_And_Posting_On_Either_Side_Of_Reference_Block(
        bool settleAfterBalanceRead, int unrelatedLiability)
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = WatchAddress;
        var sender = WatchAddress;
        var orderId = await SeedOrderAsync(network.Id, token, sender, 20m);
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await DbAsync();
            await db.DepositOrders.Where(d => d.Id == orderId).ExecuteUpdateAsync(s =>
                s.SetProperty(d => d.Fee, 2m).SetProperty(d => d.ActualAmount, 18m));
            if (unrelatedLiability > 0)
                db.Balances.Add(new ColBalance(TestGuid.Next())
                    { UserId = NewUser(), Currency = CollectionCurrency.Usdt, Frozen = unrelatedLiability });
            await db.SaveChangesAsync();
        });
        var gateway = new FakeChainGateway(500) { SimulatedSweepSender = sender };
        await ActivateAsync(network, token, gateway, orderId);
        gateway.HasReceipt = true;
        gateway.ReceiptConfirmationsMet = true;
        gateway.Head = settleAfterBalanceRead ? 400 : 500;
        var reference = gateway.Head - ChainDefaults.Confirmations;
        Task SettleAsync() => NewSweepManager().RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        gateway.ReadVaultAtBlock = async block =>
        {
            block.ShouldBe(reference);
            if (!settleAfterBalanceRead) return "20000000000000000000";
            gateway.Head = 500;
            await SettleAsync();
            return "0";
        };
        var audit = GetRequiredService<VaultAuditManager>();
        await audit.RunAsync(network, token, gateway, CancellationToken.None);
        var row = await (await DbAsync()).VaultChecks.AsNoTracking().SingleAsync(v => v.TokenId == token.Id);
        row.ReferenceBlock.ShouldBe(reference);
        row.ReferenceVaultAddress.ShouldBe(token.VaultAddress);
        row.UserTotal.ShouldBe((settleAfterBalanceRead ? 18 : 0) + unrelatedLiability);
        row.Difference.ShouldBe((settleAfterBalanceRead ? -18 : 20) - unrelatedLiability);
        row.PendingCredit.ShouldBe(settleAfterBalanceRead ? 0m : 18m);
        row.PostedAfterBlock.ShouldBe(settleAfterBalanceRead ? 18m : 0m);
        row.ReconciledDifference.ShouldBe((settleAfterBalanceRead ? 0m : 2m) - unrelatedLiability);
        row.ReconciliationStatus.ShouldBe(unrelatedLiability > 0
            ? VaultReconciliationStatus.Shortfall : VaultReconciliationStatus.TimingDifference);

        if (!settleAfterBalanceRead) await SettleAsync();
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Swept);
        gateway.ReadVaultAtBlock = _ => Task.FromResult("20000000000000000000");
        await audit.RunAsync(network, token, gateway, CancellationToken.None);
        var next = await (await DbAsync()).VaultChecks.AsNoTracking().SingleAsync(v => v.TokenId == token.Id && v.Id != row.Id);
        next.PendingCredit.ShouldBe(0m);
        next.PostedAfterBlock.ShouldBe(0m);
        next.ReconciledDifference.ShouldBe(2m - unrelatedLiability);
        next.ReconciliationStatus.ShouldBe(unrelatedLiability > 0
            ? VaultReconciliationStatus.Shortfall : VaultReconciliationStatus.Surplus);
    }

    [Fact]
    public async Task Vault_Audit_Requires_Receipt_Transfer_Proof_And_Never_Treats_A_Broadcast_As_Money()
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = WatchAddress;
        var sender = WatchAddress;
        var gateway = new FakeChainGateway(500) { SimulatedSweepSender = sender };
        await ActivateAsync(network, token, gateway, await SeedOrderAsync(network.Id, token, sender, 20m));
        var audit = GetRequiredService<VaultAuditManager>();
        await audit.RunAsync(network, token, gateway, CancellationToken.None);
        var db = await DbAsync();
        var initial = await db.VaultChecks.AsNoTracking().SingleAsync(v => v.TokenId == token.Id);
        initial.ReconciliationStatus.ShouldBe(VaultReconciliationStatus.Balanced);
        initial.PendingCredit.ShouldBe(0m);

        gateway.HasReceipt = gateway.ReceiptConfirmationsMet = true;
        gateway.IncompleteReceiptLogHashes.Add((await ReadOrderTaskAsync(token.Id)).TxHash!);
        gateway.ReadVaultAtBlock = _ => Task.FromResult("20000000000000000000");
        await audit.RunAsync(network, token, gateway, CancellationToken.None);
        var uncertain = await db.VaultChecks.AsNoTracking().SingleAsync(v => v.TokenId == token.Id && v.Id != initial.Id);
        uncertain.Difference.ShouldBe(20m);
        uncertain.ReconciliationStatus.ShouldBe(VaultReconciliationStatus.Inconclusive);
        uncertain.ReconciledDifference.ShouldBeNull();
        uncertain.PendingCredit.ShouldBeNull();
        uncertain.PostedAfterBlock.ShouldBeNull();

        gateway.ReadVaultAtBlock = _ => throw new ChainRpcException("balanceOf 不可用");
        await Should.ThrowAsync<ChainRpcException>(() => audit.RunAsync(network, token, gateway, CancellationToken.None));
        (await db.VaultChecks.CountAsync(v => v.TokenId == token.Id)).ShouldBe(2);
        Fakes.FakeChainPushNotifier.Instance.VaultChecks.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(405)]
    [InlineData(380)]
    public async Task Vault_Audit_Requires_Final_Depth_And_Matching_Vault_To_Offset_A_Shortfall(int finalHead)
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        var oldVault = token.VaultAddress = WatchAddress;
        var sender = WatchAddress;
        var gateway = new FakeChainGateway(500) { SimulatedSweepSender = sender };
        var task = await ActivateAsync(network, token, gateway, await SeedOrderAsync(network.Id, token, sender, 20m));
        gateway.HasReceipt = gateway.ReceiptConfirmationsMet = true;
        await NewSweepManager().RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        (await ReadOrderTaskAsync(token.Id)).Status.ShouldBe(SweepTaskStatus.Swept);

        gateway.Head = 399;
        gateway.ReadVaultAtBlock = _ => { gateway.Head = finalHead; return Task.FromResult("0"); };
        var audit = GetRequiredService<VaultAuditManager>();
        await audit.RunAsync(network, token, gateway, CancellationToken.None);
        var db = await DbAsync();
        var uncertain = await db.VaultChecks.AsNoTracking().SingleAsync(v => v.TokenId == token.Id);
        uncertain.ReconciliationStatus.ShouldBe(VaultReconciliationStatus.Inconclusive);
        uncertain.Difference.ShouldBe(-20m);
        uncertain.ReconciledDifference.ShouldBeNull();

        token.VaultAddress = WatchAddress;
        gateway.ReadVaultAtBlock = _ => { gateway.Head = 500; return Task.FromResult("0"); };
        gateway.Head = 399;
        await audit.RunAsync(network, token, gateway, CancellationToken.None);
        var rotated = await db.VaultChecks.AsNoTracking().SingleAsync(v => v.ReferenceVaultAddress == token.VaultAddress);
        rotated.ReferenceVaultAddress.ShouldNotBe(oldVault);
        rotated.PostedAfterBlock.ShouldBe(0m);
        rotated.ReconciledDifference.ShouldBe(-20m);
        rotated.ReconciliationStatus.ShouldBe(VaultReconciliationStatus.Shortfall);
        Fakes.FakeChainPushNotifier.Instance.VaultChecks.Last().ReferenceVaultAddress.ShouldBe(token.VaultAddress);

        token.VaultAddress = oldVault;
        gateway.Head = 399;
        await db.SweepTasks.Where(t => t.Id == task).ExecuteUpdateAsync(s => s.SetProperty(t => t.TxBlockNumber, (long?)null));
        await audit.RunAsync(network, token, gateway, CancellationToken.None);
        Fakes.FakeChainPushNotifier.Instance.VaultChecks.Last().ReconciliationStatus.ShouldBe("TimingDifference");
        await db.SweepTasks.Where(t => t.Id == task).ExecuteUpdateAsync(s => s.SetProperty(t => t.TxHash, (string?)null));
        gateway.Head = 399;
        await audit.RunAsync(network, token, gateway, CancellationToken.None);
        Fakes.FakeChainPushNotifier.Instance.VaultChecks.Last().ReconciliationStatus.ShouldBe("Inconclusive");
    }

    [Fact]
    public async Task Vault_Audit_Rejects_Unknown_Token_Without_A_Check_Or_Notification()
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.Symbol = "OTHER";
        token.VaultAddress = WatchAddress;
        var manager = GetRequiredService<VaultAuditManager>();
        await Should.ThrowAsync<InvalidOperationException>(() =>
            manager.RunAsync(network, token, new FakeChainGateway(500), CancellationToken.None));
        (await (await DbAsync()).VaultChecks.AnyAsync(row => row.TokenId == token.Id)).ShouldBeFalse();
        Fakes.FakeChainPushNotifier.Instance.VaultChecks.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(WithdrawStatus.Processing, true, null, 8, true)]
    [InlineData(WithdrawStatus.Broadcasting, false, true, 8, true)]
    [InlineData(WithdrawStatus.Completed, false, true, 7, true)]
    [InlineData(WithdrawStatus.Completed, false, true, 8, false)]
    [InlineData(WithdrawStatus.Broadcasting, true, false, 7, false)]
    public async Task Vault_Audit_Checks_Withdrawals_By_Actual_Sender_And_Nonce_At_Reference_Block(
        WithdrawStatus status, bool walletIsVault, bool? senderWasVault, long confirmedNonce, bool needsReview)
    {
        var (network, token, _) = await SeedChainAsync();
        token.VaultAddress = WatchAddress;
        var separate = WatchAddress;
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await DbAsync();
            await db.Networks.Where(n => n.Id == network.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.WithdrawVaultAddress, walletIsVault ? token.VaultAddress : separate));
            db.WithdrawOrders.Add(new ColWithdrawOrder(TestGuid.Next())
            {
                Currency = CollectionCurrency.Usdt, NetworkName = network.Name, ToAddress = WatchAddress, Amount = 10m,
                ActualAmount = 10m, UserId = NewUser(), Status = status, StatusChangedAt = TestClock.Now, CreationTime = TestClock.Now,
                BroadcastSenderAddress = senderWasVault.HasValue ? (senderWasVault.Value ? token.VaultAddress : separate) : null,
                NonceUsed = senderWasVault.HasValue ? 7 : null, TxHash = senderWasVault.HasValue ? "0xwithdraw" : null,
            });
            await db.SaveChangesAsync();
        });
        var gateway = new FakeChainGateway(500) { ConfirmedTxCount = confirmedNonce };
        await GetRequiredService<VaultAuditManager>().RunAsync(network, token, gateway, CancellationToken.None);
        var check = await (await DbAsync()).VaultChecks.AsNoTracking().SingleAsync(x => x.TokenId == token.Id);
        check.ReconciliationStatus.ShouldBe(needsReview ? VaultReconciliationStatus.Inconclusive : VaultReconciliationStatus.Balanced);
        check.Difference.ShouldBe(0m);
        check.ReconciledDifference.ShouldBe(needsReview ? null : 0m);
    }

    [Fact]
    public async Task Vault_Audit_Does_Not_Record_A_Truncated_Liability_Total()
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = WatchAddress;
        const decimal max = 9_999_999_999.999999999999999999m;
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true))
        {
            var db = await GetCollectionDbAsync();
            for (var i = 0; i < 5; i++)
            {
                db.Balances.Add(new ColBalance(Guid.NewGuid())
                {
                    UserId = Guid.NewGuid(), Currency = CollectionCurrency.Usdt, Balance = max, Frozen = max,
                });
            }
            await uow.CompleteAsync();
        }

        await GetRequiredService<VaultAuditManager>().RunAsync(network, token, new FakeChainGateway(500), CancellationToken.None);
        (await (await DbAsync()).VaultChecks.AnyAsync(row => row.TokenId == token.Id)).ShouldBeFalse();
        Fakes.FakeChainPushNotifier.Instance.VaultChecks.ShouldBeEmpty();
    }

    [Fact]
    public async Task Sweep_Revert_Marks_Task_Failed_Manual_And_Keeps_Orders()
    {
        var rvUser = NewUser();
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500)
        {
            HasReceipt = true,
            ReceiptStatusOverride = 0,
        };

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId, userId: rvUser);
        await ActivateAsync(network, usdt, gateway, orderId);

        var manager = NewSweepManager();
        await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        (await ReadOrderTaskAsync(usdt.Id)).Status.ShouldBe(SweepTaskStatus.Sweeping);
        gateway.ReceiptConfirmationsMet = true;
        await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);

        var task = (await DbAsync()).SweepTasks.Single(t => t.TokenId == usdt.Id);
        task.Status.ShouldBe(SweepTaskStatus.Failed);
        task.Retryable.ShouldBeFalse();
        task.TxHash.ShouldBeNull();
        task.NonceUsed.ShouldBeNull();
        var order = await ReadOrderAsync(orderId);
        order.Status.ShouldBe(DepositOrderStatus.Sweeping);
        (await DbAsync()).Balances.Count(b => b.UserId == rvUser).ShouldBe(0);
    }

    [Fact]
    public async Task Failed_Retryable_Resign_Reuses_Same_Nonce()
    {
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500);

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId);
        await ActivateAsync(network, usdt, gateway, orderId);

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetCollectionDbAsync();
            await dbContext.SweepTasks
                .Where(t => t.TokenId == usdt.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.BroadcastAt, (DateTime?)TestClock.Now.AddMinutes(-40)));
            await uow.CompleteAsync();
        }

        var manager = NewSweepManager();
        await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);

        var retried = (await DbAsync()).SweepTasks.Single(t => t.TokenId == usdt.Id);
        retried.TxHash.ShouldNotBeNull();
        retried.TxHash.ShouldNotBe("0xfake-1");
        gateway.Broadcasts.Count.ShouldBe(2);
        gateway.Broadcasts[0].Nonce.ShouldBe(gateway.Broadcasts[1].Nonce);
        retried.NonceUsed.ShouldBe(gateway.Broadcasts[1].Nonce);
    }

    [Theory]
    [InlineData(ReplacementReceipt.Shallow)]
    [InlineData(ReplacementReceipt.Malformed)]
    [InlineData(ReplacementReceipt.TimedOut)]
    [InlineData(ReplacementReceipt.IncompleteTransferProof)]
    [InlineData(ReplacementReceipt.InterruptedWithVaultCleared)]
    public async Task Original_Hash_Can_Win_After_A_Replacement_And_Vault_Change(ReplacementReceipt replacementReceipt)
    {
        var user = NewUser();
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        var vault = "0x" + new string('a', 40);
        token.VaultAddress = vault;
        var watched = WatchAddress;
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, token, watched, 20m, addressId, userId: user);
        var gateway = new FakeChainGateway(head: 500) { SimulatedSweepSender = watched };
        await ActivateAsync(network, token, gateway, orderId);
        var original = await ReadOrderTaskAsync(token.Id);
        original.BroadcastVaultAddress.ShouldBe(vault);
        var originalHash = original.TxHash;
        originalHash.ShouldNotBeNull();

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var db = await GetCollectionDbAsync();
            await db.SweepTasks.Where(t => t.Id == original.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.BroadcastAt, TestClock.Now.AddMinutes(-40)));
            await uow.CompleteAsync();
        }

        token.VaultAddress = "0x" + new string('b', 40);
        var manager = NewSweepManager();
        async Task RoundAsync(CancellationToken stopping = default)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            await manager.RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
                TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, deadline.Token);
        }
        await RoundAsync();
        var replacement = await ReadOrderTaskAsync(token.Id);
        replacement.TxHash.ShouldNotBeNull();
        replacement.TxHash.ShouldNotBe(originalHash);
        replacement.PreviousTxHashes.ShouldNotBeNull();
        replacement.PreviousTxHashes.ShouldContain(originalHash);
        gateway.Broadcasts.Count.ShouldBe(2);
        gateway.Broadcasts.Select(call => call.Nonce).ShouldBe(new[] { original.NonceUsed!.Value, original.NonceUsed.Value });

        gateway.HasReceipt = true;
        gateway.ReceiptHashes = [originalHash, replacement.TxHash];
        if (replacementReceipt == ReplacementReceipt.IncompleteTransferProof)
        {
            gateway.IncompleteReceiptLogHashes.Add(replacement.TxHash);
        }
        else
        {
            gateway.ShallowReceiptHashes = [replacement.TxHash];
        }
        gateway.ReceiptConfirmationsMet = true;
        var receiptReads = new List<string>();
        var candidateCanceled = false;
        using var interrupted = new CancellationTokenSource();
        gateway.BeforeCancellableReceiptRead = async (hash, ct) =>
        {
            receiptReads.Add(hash);
            if (hash != replacement.TxHash)
            {
                return;
            }
            if (replacementReceipt == ReplacementReceipt.InterruptedWithVaultCleared)
            {
                interrupted.Cancel();
                ct.ThrowIfCancellationRequested();
            }
            if (replacementReceipt == ReplacementReceipt.Malformed)
            {
                throw new ChainRpcException("simulated malformed receipt");
            }
            if (replacementReceipt == ReplacementReceipt.TimedOut)
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                }
                finally
                {
                    candidateCanceled = ct.IsCancellationRequested;
                }
            }
        };
        if (replacementReceipt == ReplacementReceipt.InterruptedWithVaultCleared)
        {
            token.VaultAddress = null;
            await Should.ThrowAsync<OperationCanceledException>(() => RoundAsync(interrupted.Token));
        }
        await RoundAsync();
        await RoundAsync();
        candidateCanceled.ShouldBe(replacementReceipt == ReplacementReceipt.TimedOut);
        receiptReads.ShouldBe([replacement.TxHash, originalHash]);
        if (replacementReceipt == ReplacementReceipt.IncompleteTransferProof)
        {
            gateway.ReceiptLogReads.ShouldBe([replacement.TxHash, originalHash]);
        }
        var settled = await ReadOrderTaskAsync(token.Id);
        settled.TxHash.ShouldBe(originalHash);
        (settled.PreviousTxHashes ?? []).ShouldBeEmpty();
        settled.Status.ShouldBe(SweepTaskStatus.Swept);
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Swept);
        gateway.BroadcastCount.ShouldBe(2);
        await AssertSweepCreditAsync(user, orderId, expected: true);
    }

    public enum ReplacementReceipt
    {
        Shallow,
        Malformed,
        TimedOut,
        IncompleteTransferProof,
        InterruptedWithVaultCleared,
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Untrusted_Sweep_Receipt_Remains_Pending_Past_Grace_Without_Rebroadcast(bool malformedResponse)
    {
        var user = NewUser();
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = "0x" + new string('a', 40);
        var watched = WatchAddress;
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, token, watched, 20m, addressId, userId: user);
        var gateway = new FakeChainGateway(head: 500);
        await ActivateAsync(network, token, gateway, orderId);
        var sent = gateway.Broadcasts.Single();
        var broadcastAt = DateTime.UtcNow.AddMinutes(-40);

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true))
        {
            var db = await GetCollectionDbAsync();
            await db.SweepTasks.Where(t => t.TokenId == token.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.BroadcastAt, broadcastAt));
            await uow.CompleteAsync();
        }

        gateway.HasReceipt = true;
        gateway.ReceiptConfirmationsMet = true;
        gateway.ReceiptStatusOverride = 2;
        var receiptReads = new List<string>();
        gateway.BeforeReceiptRead = hash =>
        {
            receiptReads.Add(hash);
            return malformedResponse
                ? Task.FromException(new ChainRpcException("simulated malformed receipt"))
                : Task.CompletedTask;
        };
        var manager = NewSweepManager();
        for (var round = 0; round < 2; round++)
        {
            await manager.RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
                TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        }

        receiptReads.ShouldBe([sent.Hash, sent.Hash]);
        gateway.Broadcasts.Single().Hash.ShouldBe(sent.Hash);
        var pending = await ReadOrderTaskAsync(token.Id);
        pending.Status.ShouldBe(SweepTaskStatus.Sweeping);
        pending.TxHash.ShouldBe(sent.Hash);
        pending.NonceUsed.ShouldBe(sent.Nonce);
        pending.BroadcastAt.ShouldNotBeNull().ShouldBe(broadcastAt, TimeSpan.FromMilliseconds(1));
        pending.TxBlockNumber.ShouldBeNull();
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Sweeping);
        await AssertSweepCreditAsync(user, orderId, expected: false);
    }

    [Fact]
    public async Task Confirmed_Sweep_Settles_Before_Working_Through_A_Large_Queue()
    {
        const int backlogSize = 256;
        var user = NewUser();
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = "0x" + new string('a', 40);
        var watched = WatchAddress;
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, token, watched, 20m, addressId, userId: user);
        var gateway = new FakeChainGateway(head: 500) { SimulatedSweepSender = watched };
        await ActivateAsync(network, token, gateway, orderId);
        var originalHash = gateway.Broadcasts.Single().Hash;
        gateway.HasReceipt = true;
        gateway.ReceiptHashes = [originalHash];
        gateway.ReceiptConfirmationsMet = true;

        await SeedSweepBacklogAsync(token, backlogSize, DateTime.UtcNow);

        int? queuedAtReceipt = null;
        gateway.BeforeReceiptRead = async hash =>
        {
            if (hash == originalHash)
            {
                queuedAtReceipt = await CountQueuedAsync();
            }
        };

        await NewSweepManager().RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);

        queuedAtReceipt.ShouldBe(backlogSize);
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Swept);
        (await CountQueuedAsync()).ShouldBe(backlogSize - ChainDefaults.SweepTaskBatchSize);
        await AssertSweepCreditAsync(user, orderId, expected: true);

        async Task<int> CountQueuedAsync()
        {
            using var read = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
            var db = await GetCollectionDbAsync();
            var count = await db.SweepTasks.CountAsync(t => t.TokenId == token.Id && t.Status == SweepTaskStatus.Queued);
            await read.CompleteAsync();
            return count;
        }
    }

    [Fact]
    public async Task Sweep_Receipt_Batch_Rotates_Past_Unresolved_Older_Attempts()
    {
        const int receiptBatchSize = ChainDefaults.SweepTaskBatchSize;
        var user = NewUser();
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = "0x" + new string('a', 40);
        var watched = WatchAddress;
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, token, watched, 20m, addressId, userId: user);
        var gateway = new FakeChainGateway(head: 500) { SimulatedSweepSender = watched };
        await ActivateAsync(network, token, gateway, orderId);
        var targetHash = gateway.Broadcasts.Single().Hash;
        gateway.HasReceipt = true;
        gateway.ReceiptHashes = [targetHash];
        gateway.ReceiptConfirmationsMet = true;
        await SeedSweepBacklogAsync(token, receiptBatchSize, DateTime.UtcNow.AddHours(-1), withBroadcast: true);

        var queried = new List<string>();
        gateway.BeforeReceiptRead = hash =>
        {
            queried.Add(hash);
            return hash == targetHash ? Task.CompletedTask : Task.FromException(new ChainRpcException("simulated malformed receipt"));
        };

        await RoundAsync();
        queried.Count.ShouldBe(receiptBatchSize);
        queried.Distinct().Count().ShouldBe(receiptBatchSize);
        queried.ShouldNotContain(targetHash);
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Sweeping);

        queried.Clear();
        await RoundAsync();
        queried.First().ShouldBe(targetHash);
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Swept);
        gateway.Broadcasts.Single().Hash.ShouldBe(targetHash);
        await AssertSweepCreditAsync(user, orderId, expected: true);

        Task RoundAsync() => NewSweepManager().RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
    }

    [Fact]
    public async Task Gas_Send_With_Unknown_Result_Reuses_Saved_Nonce()
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = "0x" + new string('a', 40);
        var watched = WatchAddress;
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, token, watched, 20m, addressId);
        var gateway = new FakeChainGateway(head: 500) { TxCountSeed = 61 };
        gateway.BnbBalances[watched] = 0m;
        gateway.AfterBroadcast = (_, _, _) => throw new ChainRpcException("gas response lost");
        await ActivateAsync(network, token, gateway, orderId);
        var attempt = await ReadOrderTaskAsync(token.Id);
        attempt.GasNonceUsed.ShouldBe(61);
        attempt.GasTxHash.ShouldBe(gateway.Broadcasts.Single().Hash);
        gateway.AfterBroadcast = null;
        gateway.TxCountSeed = 90;
        await NewSweepManager().RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        gateway.Broadcasts.Select(call => call.Nonce).ShouldBe(new long[] { 61, 61 });
        gateway.Broadcasts.Select(call => call.Hash).Distinct().Single().ShouldBe(attempt.GasTxHash);
        (await ReadOrderTaskAsync(token.Id)).GasTxHash.ShouldBe(attempt.GasTxHash);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task Funding_Recovery_Uses_Address_Balance_And_Confirmed_Nonce(bool legacyNonceOnly, bool independentlyFunded)
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = "0x" + new string('a', 40);
        var watched = WatchAddress;
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, token, watched, 20m, addressId);
        var gateway = new FakeChainGateway(head: 500) { TxCountSeed = 61 };
        gateway.BnbBalances[watched] = 0m;
        gateway.AfterBroadcast = (_, _, _) => throw new ChainRpcException("unknown funding result");
        await ActivateAsync(network, token, gateway, orderId);
        var attempt = await ReadOrderTaskAsync(token.Id);
        attempt.GasNonceUsed.ShouldBe(61);
        if (legacyNonceOnly)
        {
            using var edit = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
            var db = await GetCollectionDbAsync();
            await db.SweepTasks.Where(row => row.Id == attempt.Id).ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.GasTxHash, (string?)null)
                .SetProperty(row => row.GasSignedTransaction, (string?)null));
            await edit.CompleteAsync();
        }

        gateway.AfterBroadcast = null;
        gateway.TxCountSeed = 62;
        gateway.BnbBalances[watched] = independentlyFunded ? 0.001m : 0m;
        gateway.ConfirmedTxCount = 61;
        if (!independentlyFunded)
        {
            await NewSweepManager().RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
                TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
            (await ReadOrderTaskAsync(token.Id)).Status.ShouldBe(SweepTaskStatus.Fueling);
            gateway.ConfirmedTxCount = 62;
        }
        await NewSweepManager().RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        var resumed = await ReadOrderTaskAsync(token.Id);
        if (independentlyFunded)
        {
            resumed.Status.ShouldBe(SweepTaskStatus.Sweeping);
            resumed.TxHash.ShouldNotBeNull();
        }
        else
        {
            resumed.Status.ShouldBe(SweepTaskStatus.Failed);
            resumed.Retryable.ShouldBeFalse();
            resumed.TxHash.ShouldBeNull();
        }
        gateway.Broadcasts.Count(call => call.DataHex.Length == 0).ShouldBe(1);
    }

    [Fact]
    public async Task Sweep_Lost_Send_Response_Settles_Original_Hash_Once_After_Restart()
    {
        var user = NewUser();
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = "0x" + new string('a', 40);
        var watched = WatchAddress;
        var gateway = new FakeChainGateway(head: 500) { TxCountSeed = 41, SimulatedSweepSender = watched };
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, token, watched, 20m, addressId, userId: user);
        (string To, string Data, long Nonce, ColSweepTask Task)? broadcast = null;
        gateway.AfterBroadcast = async (to, data, nonce) =>
        {
            using var read = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
            var db = await GetCollectionDbAsync();
            var saved = await db.SweepTasks.AsNoTracking().SingleAsync(t => t.TokenId == token.Id);
            await read.CompleteAsync();
            broadcast = (to, data, nonce, saved);
            throw new ChainRpcException("the node accepted the broadcast but the response was lost");
        };

        await ActivateAsync(network, token, gateway, orderId);
        broadcast.HasValue.ShouldBeTrue();
        var observed = broadcast.GetValueOrDefault();
        observed.To.ShouldBe(token.ContractAddress);
        observed.Data.ShouldStartWith("0xa9059cbb" + new string('0', 24) + new string('a', 40));
        observed.Nonce.ShouldBe(41);
        observed.Task.NonceUsed.ShouldBe(41);
        observed.Task.BroadcastAt.ShouldNotBeNull();
        gateway.Broadcasts.Count.ShouldBe(1);
        var originalHash = gateway.Broadcasts.Single().Hash;
        observed.Task.TxHash.ShouldBe(originalHash);
        (await ReadOrderTaskAsync(token.Id)).TxHash.ShouldBe(originalHash);
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Sweeping);
        var beforeSettlement = await DbAsync();
        (await beforeSettlement.Balances.CountAsync(row => row.UserId == user)).ShouldBe(0);

        gateway.AfterBroadcast = null;
        gateway.HasReceipt = true;
        gateway.ReceiptConfirmationsMet = true;
        gateway.ReceiptHashes = [originalHash];
        using var restartScope = ServiceProvider.CreateScope();
        var restarted = restartScope.ServiceProvider.GetRequiredService<SweepManager>().WithMasterKey("test-master-key");
        for (var round = 0; round < 2; round++)
        {
            await restarted.RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
                TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        }

        gateway.BroadcastCount.ShouldBe(1);
        var settled = await ReadOrderTaskAsync(token.Id);
        settled.TxHash.ShouldBe(originalHash);
        (settled.PreviousTxHashes ?? []).ShouldBeEmpty();
        settled.Status.ShouldBe(SweepTaskStatus.Swept);
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Swept);

        using var check = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
        var collection = await GetCollectionDbAsync();
        var ledger = await GetRequiredService<IDbContextProvider<LedgerDbContext>>().GetDbContextAsync();
        var depositKey = BalanceIdempotencyKeys.ForDepositOrder(orderId);
        (await collection.Balances.SingleAsync(row => row.UserId == user)).Balance.ShouldBe(20m);
        (await collection.BalanceTxns.CountAsync(row => row.UserId == user && row.IdempotencyKey == depositKey)).ShouldBe(1);
        (await ledger.Vouchers.CountAsync(row => row.BizRefId == depositKey && row.BizType == FinanceBizTypes.Deposit
            && row.Phase == FinanceBizTypes.Phases.Pay)).ShouldBe(1);
        await check.CompleteAsync();
    }

    [Fact]
    public async Task Sweep_Interrupted_Before_Node_Acceptance_Reuses_Saved_Nonce_And_Credits_Once()
    {
        var user = NewUser();
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = "0x" + new string('a', 40);
        var watched = WatchAddress;
        var gateway = new FakeChainGateway(head: 500) { TxCountSeed = 41, SimulatedSweepSender = watched };
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, token, watched, 20m, addressId, userId: user);
        var depositKey = BalanceIdempotencyKeys.ForDepositOrder(orderId);
        gateway.BeforeSend = () => throw new OperationCanceledException("worker stopped before the RPC accepted the transaction");

        await Should.ThrowAsync<OperationCanceledException>(() => ActivateAsync(network, token, gateway, orderId));

        var interrupted = await ReadOrderTaskAsync(token.Id);
        interrupted.Status.ShouldBe(SweepTaskStatus.Sweeping);
        interrupted.TxHash.ShouldNotBeNull();
        interrupted.NonceUsed.ShouldBe(41);
        interrupted.BroadcastAt.ShouldNotBeNull();
        gateway.Broadcasts.ShouldBeEmpty();
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Sweeping);
        await AssertCreditAsync(expected: false);

        gateway.BeforeSend = null;
        gateway.TxCountSeed = 90;
        using var restartScope = ServiceProvider.CreateScope();
        var restarted = restartScope.ServiceProvider.GetRequiredService<SweepManager>().WithMasterKey("test-master-key");
        Task RunRestartedRoundAsync() => restarted.RunTokenRoundAsync(network, token, gateway,
            12, null, 0.005m, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120),
            0.02m, CancellationToken.None);
        await RunRestartedRoundAsync();
        gateway.Broadcasts.ShouldBeEmpty();

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true))
        {
            var db = await GetCollectionDbAsync();
            await db.SweepTasks.Where(row => row.Id == interrupted.Id)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.BroadcastAt, TestClock.Now.AddMinutes(-40)));
            await uow.CompleteAsync();
        }

        await RunRestartedRoundAsync();
        gateway.Broadcasts.Count.ShouldBe(1);
        var sent = gateway.Broadcasts.Single();
        sent.Nonce.ShouldBe(41);
        var retry = await ReadOrderTaskAsync(token.Id);
        retry.TxHash.ShouldBe(sent.Hash);
        retry.TxHash.ShouldNotBe(interrupted.TxHash);
        retry.PreviousTxHashes.ShouldNotBeNull();
        retry.PreviousTxHashes.ShouldContain(interrupted.TxHash);
        await AssertCreditAsync(expected: false);

        gateway.HasReceipt = true;
        gateway.ReceiptConfirmationsMet = true;
        gateway.ReceiptHashes = [sent.Hash];
        await RunRestartedRoundAsync();
        await RunRestartedRoundAsync();

        gateway.Broadcasts.Count.ShouldBe(1);
        var completed = await ReadOrderTaskAsync(token.Id);
        completed.Status.ShouldBe(SweepTaskStatus.Swept);
        completed.TxHash.ShouldBe(sent.Hash);
        (completed.PreviousTxHashes ?? []).ShouldBeEmpty();
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Swept);
        await AssertCreditAsync(expected: true);

        async Task AssertCreditAsync(bool expected)
        {
            using var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
            var collection = await GetCollectionDbAsync();
            var ledger = await GetRequiredService<IDbContextProvider<LedgerDbContext>>().GetDbContextAsync();
            var balances = await collection.Balances.Where(row => row.UserId == user).ToListAsync();
            if (expected)
            {
                balances.Single().Balance.ShouldBe(20m);
            }
            else
            {
                balances.ShouldBeEmpty();
            }
            var count = expected ? 1 : 0;
            (await collection.BalanceTxns.CountAsync(row => row.UserId == user && row.IdempotencyKey == depositKey)).ShouldBe(count);
            (await ledger.Vouchers.CountAsync(row => row.BizRefId == depositKey && row.BizType == FinanceBizTypes.Deposit
                && row.Phase == FinanceBizTypes.Phases.Pay)).ShouldBe(count);
            await uow.CompleteAsync();
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Sweep_Rejects_Credit_Without_Confirmed_Transfer_Proof(int receiptStatus)
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500)
        {
            HasReceipt = true, ReceiptConfirmationsMet = true, ReceiptStatusOverride = receiptStatus,
        };
        var user = NewUser();
        var watched = WatchAddress;
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, token, watched, 20m, addressId);
        await ActivateAsync(network, token, gateway, orderId);

        var manager = NewSweepManager();
        await manager.RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);

        var task = (await DbAsync()).SweepTasks.Single(t => t.TokenId == token.Id);
        task.Status.ShouldBe(receiptStatus == 1 ? SweepTaskStatus.Failed : SweepTaskStatus.Sweeping);
        if (receiptStatus == 1)
        {
            task.FailReason!.ShouldContain("未包含与本单匹配的代币转账");
        }
        (await ReadOrderAsync(orderId)).Status.ShouldBe(DepositOrderStatus.Sweeping);
        (await DbAsync()).Balances.Count(b => b.UserId == user).ShouldBe(0);
    }

    [Fact]
    public async Task Insufficient_Confirmations_Keeps_TxHash_And_Does_Not_Resign()
    {
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500);
        gateway.HasReceipt = true;
        gateway.ReceiptConfirmationsMet = false;

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId);
        await ActivateAsync(network, usdt, gateway, orderId);

        var manager = NewSweepManager();
        await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        var task = (await DbAsync()).SweepTasks.Single(t => t.TokenId == usdt.Id);

        var hashAfterFirst = task.TxHash;
        hashAfterFirst.ShouldNotBeNull();
        task.Status.ShouldBe(SweepTaskStatus.Sweeping);
        task.TxBlockNumber.ShouldBe(495L);
        var linkedOrder = await ReadOrderAsync(orderId);
        linkedOrder.Status.ShouldBe(DepositOrderStatus.Sweeping);

        await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        (await DbAsync()).SweepTasks.Single(t => t.TokenId == usdt.Id).TxHash.ShouldBe(hashAfterFirst);
        gateway.BroadcastCount.ShouldBe(1);
    }

    [Fact]
    public async Task Failed_Retryable_Task_Is_Pulled_Back_After_Cooldown()
    {
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500);

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId);
        await ActivateAsync(network, usdt, gateway, orderId);

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetCollectionDbAsync();
            await dbContext.SweepTasks
                .Where(t => t.TokenId == usdt.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.Status, SweepTaskStatus.Failed)
                    .SetProperty(t => t.Retryable, true)
                    .SetProperty(t => t.BroadcastAt, (DateTime?)TestClock.Now.AddMinutes(-40))
                    .SetProperty(t => t.StatusChangedAt, TestClock.Now.AddMinutes(-20)));
            await uow.CompleteAsync();
        }

        var manager = NewSweepManager();
        await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);

        var afterRetry = await ReadOrderTaskAsync(usdt.Id);
        afterRetry.Status.ShouldBe(SweepTaskStatus.Sweeping);
        afterRetry.TxHash.ShouldNotBeNull();
        afterRetry.TxHash.ShouldNotBe("0xfake-1");
        gateway.BroadcastCount.ShouldBe(2);
    }

    private async Task<ColSweepTask> ReadOrderTaskAsync(Guid tokenId)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var result = await dbContext.SweepTasks.AsNoTracking().SingleAsync(t => t.TokenId == tokenId);
        await uow.CompleteAsync();
        return result;
    }

    private async Task AssertSweepCreditAsync(Guid userId, Guid orderId, bool expected)
    {
        using var read = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
        var collection = await GetCollectionDbAsync();
        var ledger = await GetRequiredService<IDbContextProvider<LedgerDbContext>>().GetDbContextAsync();
        var depositKey = BalanceIdempotencyKeys.ForDepositOrder(orderId);
        var balance = await collection.Balances.SingleOrDefaultAsync(row => row.UserId == userId);
        if (expected)
        {
            balance.ShouldNotBeNull().Balance.ShouldBe(20m);
        }
        else
        {
            balance.ShouldBeNull();
        }
        var count = expected ? 1 : 0;
        (await collection.BalanceTxns.CountAsync(row => row.UserId == userId && row.IdempotencyKey == depositKey)).ShouldBe(count);
        (await ledger.Vouchers.CountAsync(row => row.BizRefId == depositKey && row.BizType == FinanceBizTypes.Deposit
            && row.Phase == FinanceBizTypes.Phases.Pay)).ShouldBe(count);
        await read.CompleteAsync();
    }

    private async Task SeedSweepBacklogAsync(ColToken token, int count, DateTime createdAt, bool withBroadcast = false)
    {
        using var seed = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var db = await GetCollectionDbAsync();
        for (var index = 0; index < count; index++)
        {
            var address = new ColDepositAddress(TestGuid.Next())
            {
                UserId = NewUser(), NetworkId = token.NetworkId, Address = WatchAddress,
                AddressIndex = 1000 + index, CreationTime = createdAt,
            };
            var task = new ColSweepTask(TestGuid.Next())
            {
                NetworkId = token.NetworkId, TokenId = token.Id, UserId = address.UserId, AddressId = address.Id,
                Address = address.Address, AddressIndex = address.AddressIndex, Amount = 20m,
                Status = withBroadcast ? SweepTaskStatus.Sweeping : SweepTaskStatus.Queued,
                TxHash = withBroadcast ? $"0x{index:x64}" : null,
                BroadcastAt = withBroadcast ? createdAt : null,
                NonceUsed = withBroadcast ? 41L : null,
                BroadcastVaultAddress = withBroadcast ? token.VaultAddress : null,
                CreationTime = createdAt, StatusChangedAt = createdAt,
            };
            db.DepositAddresses.Add(address);
            db.SweepTasks.Add(task);
            db.DepositOrders.Add(new ColDepositOrder(TestGuid.Next())
            {
                NetworkId = token.NetworkId, TokenId = token.Id, UserId = address.UserId, AddressId = address.Id,
                ToAddress = address.Address, FromAddress = "0xfrom", TxHash = $"0x{1000 + index:x64}",
                RawAmount = "20000000000000000000", Amount = 20m, BlockNumber = 120,
                Status = withBroadcast ? DepositOrderStatus.Sweeping : DepositOrderStatus.Confirmed,
                SweepTaskId = task.Id, CreationTime = createdAt,
            });
        }
        await seed.CompleteAsync();
    }

    [Fact]
    public async Task Sweep_Confirmation_Credits_Balance_And_Creates_TopUp_Order_Exactly_Once()
    {
        var scUser = NewUser();
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500);
        gateway.HasReceipt = true;
        gateway.SimulatedSweepSender = watched;
        gateway.ReceiptConfirmationsMet = true;

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId, userId: scUser);
        await ActivateAsync(network, usdt, gateway, orderId);

        var manager = NewSweepManager();
        await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);

        var dbContext = await DbAsync();
        (await dbContext.Balances.SingleAsync(b => b.UserId == scUser)).Balance.ShouldBe(20m);
        var order = await dbContext.DepositOrders.SingleAsync(o => o.Id == orderId);
        order.Status.ShouldBe(DepositOrderStatus.Swept);

        var ledger = GetRequiredService<AbpAdmin.Ledger.Integration.Contracts.ILedgerIntegrationService>();
        (await ledger.GetBalanceAsync(new AbpAdmin.Ledger.Integration.Contracts.AccountRef(
            AbpAdmin.Ledger.Integration.Contracts.FinanceAccountCodes.UserAvailable,
            AbpAdmin.Ledger.Integration.Contracts.FinOwnerType.User, scUser.ToString()), "USDT")).ShouldBe(20m);
        (await ledger.GetBalanceAsync(new AbpAdmin.Ledger.Integration.Contracts.AccountRef(
            AbpAdmin.Ledger.Integration.Contracts.FinanceAccountCodes.OnChainAsset,
            AbpAdmin.Ledger.Integration.Contracts.FinOwnerType.Platform, ""), "USDT")).ShouldBe(20m);

        await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        var after = await DbAsync();
        after.Balances.Single(b => b.UserId == scUser).Balance.ShouldBe(20m);
        (await ledger.GetBalanceAsync(new AbpAdmin.Ledger.Integration.Contracts.AccountRef(
            AbpAdmin.Ledger.Integration.Contracts.FinanceAccountCodes.UserAvailable,
            AbpAdmin.Ledger.Integration.Contracts.FinOwnerType.User, scUser.ToString()), "USDT")).ShouldBe(20m);
        (await ledger.GetBalanceAsync(new AbpAdmin.Ledger.Integration.Contracts.AccountRef(
            AbpAdmin.Ledger.Integration.Contracts.FinanceAccountCodes.OnChainAsset,
            AbpAdmin.Ledger.Integration.Contracts.FinOwnerType.Platform, ""), "USDT")).ShouldBe(20m);
    }

    [Fact]
    public async Task Deposit_Fee_Snapshot_And_Net_Credit()
    {
        var scUser = NewUser();
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        await SetNetworkDepositPolicyAsync(network.Id, feeRate: 0.001m, autoMax: 5000m);
        var gateway = new FakeChainGateway(head: 500);
        gateway.HasReceipt = true;
        gateway.SimulatedSweepSender = watched;
        gateway.ReceiptConfirmationsMet = true;

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId, userId: scUser);
        using (var suow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var sdb = await GetCollectionDbAsync();
            await sdb.DepositOrders.Where(o => o.Id == orderId).ExecuteUpdateAsync(x => x
                .SetProperty(o => o.FeeRateSnapshot, 0.001m)
                .SetProperty(o => o.Fee, 0.02m)
                .SetProperty(o => o.ActualAmount, 19.98m));
            await suow.CompleteAsync();
        }

        await ActivateAsync(network, usdt, gateway, orderId);
        var manager = NewSweepManager();
        for (var i = 0; i < 3; i++)
        {
            await manager.RunTokenRoundAsync(network, usdt, gateway, 12, null, 0.005m,
                TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        }

        var dbContext = await DbAsync();
        var order = await dbContext.DepositOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
        order.Status.ShouldBe(DepositOrderStatus.Swept);

        (await dbContext.Balances.SingleAsync(b => b.UserId == scUser)).Balance.ShouldBe(19.98m);

        var ledger = GetRequiredService<AbpAdmin.Ledger.Integration.Contracts.ILedgerIntegrationService>();
        (await ledger.GetBalanceAsync(new AbpAdmin.Ledger.Integration.Contracts.AccountRef(
            AbpAdmin.Ledger.Integration.Contracts.FinanceAccountCodes.UserAvailable,
            AbpAdmin.Ledger.Integration.Contracts.FinOwnerType.User, scUser.ToString()), "USDT")).ShouldBe(19.98m);
        (await ledger.GetBalanceAsync(new AbpAdmin.Ledger.Integration.Contracts.AccountRef(
            AbpAdmin.Ledger.Integration.Contracts.FinanceAccountCodes.WithdrawFeeIncome,
            AbpAdmin.Ledger.Integration.Contracts.FinOwnerType.Platform, ""), "USDT")).ShouldBe(0.02m);
    }

    [Fact]
    public async Task Large_Deposit_Stays_Confirmed_Until_Approved()
    {
        var scUser = NewUser();
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        await SetNetworkDepositPolicyAsync(network.Id, feeRate: 0m, autoMax: 20m);
        var gateway = new FakeChainGateway(head: 500);

        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, usdt, watched, 25m, addressId, userId: scUser, blockNumber: 480);
        var admin = GetRequiredService<Services.CollectionNetworkAdminAppService>();
        var pendingError = await Should.ThrowAsync<BusinessException>(() => admin.ApproveLargeDepositAsync(orderId));
        pendingError.Code.ShouldBe(CollectionErrorCodes.DepositNotReleasable);

        var scan = GetRequiredService<DepositScanManager>();
        await scan.RunTokenRoundAsync(network, usdt, gateway, 12, 50, 1440,
            TimeSpan.FromMinutes(1440), 0.9m, CancellationToken.None);

        var dbContext = await DbAsync();
        var order = await dbContext.DepositOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
        order.Status.ShouldBe(DepositOrderStatus.Confirmed);
        order.SweepTaskId.ShouldBeNull();

        var adminSvc = GetRequiredService<Services.CollectionNetworkAdminAppService>();
        var statusBefore = await adminSvc.GetStatusAsync(network.Id);
        statusBefore.HeldDepositCount.ShouldBeGreaterThanOrEqualTo(1);

        await admin.ApproveLargeDepositAsync(orderId);
        var taskId = (await ReadOrderAsync(orderId)).SweepTaskId;
        taskId.ShouldNotBeNull();
        await admin.ApproveLargeDepositAsync(orderId);
        (await ReadOrderAsync(orderId)).SweepTaskId.ShouldBe(taskId);
    }

    [Fact]
    public async Task Concurrent_Large_Deposit_Releases_Produce_One_Queued_Task()
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        var watched = WatchAddress;
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, token, watched, 6000m, addressId, DepositOrderStatus.Confirmed);

        Task Approve(IServiceProvider services) => services.GetRequiredService<Services.CollectionNetworkAdminAppService>()
            .ApproveLargeDepositAsync(orderId);

        await RunWithAddressLockAsync(addressId, beforeRelease: null, Approve, Approve, Approve);

        var db = await DbAsync();
        var task = await db.SweepTasks.AsNoTracking().SingleAsync(row => row.AddressId == addressId);
        task.Status.ShouldBe(SweepTaskStatus.Queued);
        (await ReadOrderAsync(orderId)).SweepTaskId.ShouldBe(task.Id);
    }

    [Fact]
    public async Task Scanner_And_Manual_Release_Share_One_Queued_Task()
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        var watched = WatchAddress;
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var orderId = await SeedOrderAsync(network.Id, token, watched, 25m, addressId, DepositOrderStatus.Confirmed);
        var secondId = await SeedOrderAsync(network.Id, token, watched, 30m, addressId);
        var gateway = new FakeChainGateway(head: 500);

        await RunWithAddressLockAsync(addressId, beforeRelease: null,
            services => services.GetRequiredService<Services.CollectionNetworkAdminAppService>().ApproveLargeDepositAsync(orderId),
            services => services.GetRequiredService<DepositScanManager>().RunTokenRoundAsync(network, token, gateway,
                12, 50, 1440, TimeSpan.FromMinutes(1440), 0.9m, CancellationToken.None));

        var db = await DbAsync();
        var task = await db.SweepTasks.AsNoTracking().SingleAsync(row => row.AddressId == addressId);
        task.Status.ShouldBe(SweepTaskStatus.Queued);
        var orders = await ReadOrdersAsync(token.Id);
        orders.Select(row => row.Id).ShouldBe([orderId, secondId], ignoreOrder: true);
        orders.ShouldAllBe(row => row.Status == DepositOrderStatus.Confirmed && row.SweepTaskId == task.Id);
    }

    [Fact]
    public async Task Sweep_Activation_Reloads_Orders_Linked_Before_Lock_Release()
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        token.VaultAddress = "0xvault";
        var watched = WatchAddress;
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var firstId = await SeedOrderAsync(network.Id, token, watched, 20m, addressId, DepositOrderStatus.Confirmed);
        var secondId = await SeedOrderAsync(network.Id, token, watched, 25m, addressId, DepositOrderStatus.Confirmed);
        var admin = GetRequiredService<Services.CollectionNetworkAdminAppService>();
        await admin.ApproveLargeDepositAsync(firstId);
        var taskId = (await ReadOrderAsync(firstId)).SweepTaskId!.Value;
        var gateway = new FakeChainGateway(head: 500);
        gateway.SeedTokenBalance(token, watched, 45m);

        Task RunSweep(IServiceProvider services) => services.GetRequiredService<SweepManager>().WithMasterKey("test-master-key")
            .RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
                TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);

        await RunWithAddressLockAsync(addressId,
            db => db.DepositOrders.Where(row => row.Id == secondId)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.SweepTaskId, taskId)),
            RunSweep);

        await admin.ApproveLargeDepositAsync(secondId);
        var db = await DbAsync();
        var task = await db.SweepTasks.AsNoTracking().SingleAsync(row => row.AddressId == addressId);
        task.Id.ShouldBe(taskId);
        task.Amount.ShouldBe(45m);
        task.Status.ShouldBe(SweepTaskStatus.Sweeping);
        gateway.BroadcastCount.ShouldBe(1);
        var orders = await ReadOrdersAsync(token.Id);
        orders.Select(row => row.Id).ShouldBe([firstId, secondId], ignoreOrder: true);
        orders.ShouldAllBe(row => row.Status == DepositOrderStatus.Sweeping && row.SweepTaskId == taskId);
    }

    [Fact]
    public async Task New_Deposit_Does_Not_Join_A_Retried_Already_Broadcast_Task()
    {
        var (network, token, _) = await SeedChainAsync(scanRan: true);
        var watched = WatchAddress;
        var db = await DbAsync();
        var addressId = await SeedWatchedAddressAsync(db, network.Id, watched);
        var firstId = await SeedOrderAsync(network.Id, token, watched, 20m, addressId, DepositOrderStatus.Sweeping);
        var secondId = await SeedOrderAsync(network.Id, token, watched, 25m, addressId, DepositOrderStatus.Confirmed);
        var retried = new ColSweepTask(Guid.NewGuid())
        {
            NetworkId = network.Id, TokenId = token.Id, UserId = User1, AddressId = addressId, Address = watched,
            Amount = 20m, Status = SweepTaskStatus.Queued, TxHash = "0xalready-broadcast", NonceUsed = 41,
            BroadcastAt = TestClock.Now, StatusChangedAt = TestClock.Now, CreationTime = TestClock.Now,
        };
        db.SweepTasks.Add(retried);
        await db.SaveChangesAsync();
        await db.DepositOrders.Where(row => row.Id == firstId)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.SweepTaskId, retried.Id));

        var admin = GetRequiredService<Services.CollectionNetworkAdminAppService>();
        await admin.ApproveLargeDepositAsync(secondId);
        var tasks = await db.SweepTasks.AsNoTracking().Where(row => row.AddressId == addressId).ToListAsync();
        tasks.Count.ShouldBe(2);
        var newTask = tasks.Single(row => row.Id != retried.Id);
        newTask.Status.ShouldBe(SweepTaskStatus.Queued);
        newTask.TxHash.ShouldBeNull();
        tasks.Single(row => row.Id == retried.Id).TxHash.ShouldBe(retried.TxHash);
        (await ReadOrderAsync(firstId)).SweepTaskId.ShouldBe(retried.Id);
        (await ReadOrderAsync(secondId)).SweepTaskId.ShouldBe(newTask.Id);
    }

    [Fact]
    public async Task Deposit_Gate_Boundary_Equality_AutoEnqueues_Negative_ClampsToHoldAll()
    {
        var scUser = NewUser();
        var watched = WatchAddress;
        var (network, usdt, _) = await SeedChainAsync(scanRan: true);
        usdt.VaultAddress = "0xvault";
        var gateway = new FakeChainGateway(head: 500);
        var scan = GetRequiredService<DepositScanManager>();

        await SetNetworkDepositPolicyAsync(network.Id, 0m, 20m);
        var addressId = await SeedWatchedAddressAsync(await DbAsync(), network.Id, watched);
        var boundaryId = await SeedOrderAsync(network.Id, usdt, watched, 20m, addressId, userId: scUser, blockNumber: 480);
        await scan.RunTokenRoundAsync(network, usdt, gateway, 12, 50, 1440,
            TimeSpan.FromMinutes(1440), 0.9m, CancellationToken.None);
        var dbContext = await DbAsync();
        (await dbContext.DepositOrders.AsNoTracking().SingleAsync(o => o.Id == boundaryId)).SweepTaskId.ShouldNotBeNull();

        await SetNetworkDepositPolicyAsync(network.Id, 0m, -5m);
        var heldId = await SeedOrderAsync(network.Id, usdt, watched, 30m, addressId, userId: scUser, blockNumber: 481);
        await scan.RunTokenRoundAsync(network, usdt, gateway, 12, 50, 1440,
            TimeSpan.FromMinutes(1440), 0.9m, CancellationToken.None);
        var held = await dbContext.DepositOrders.AsNoTracking().SingleAsync(o => o.Id == heldId);
        held.Status.ShouldBe(DepositOrderStatus.Confirmed);
        held.SweepTaskId.ShouldBeNull();
    }

    [Fact]
    public void Deposit_Fee_Pure_Functions()
    {
        CollectionLedgerPoster.SnapshotDepositFee(0.001m, 20m).ShouldBe((0.001m, 0.02m, 19.98m));
        CollectionLedgerPoster.SnapshotDepositFee(0m, 20m).ShouldBe((0m, 0m, 20m));
        CollectionLedgerPoster.SnapshotDepositFee(0.003m, 10.123456789m).ShouldBe((0.003m, 0.03037037m, 10.093086419m));
        CollectionLedgerPoster.SnapshotDepositFee(0.001m, null).ShouldBe((0.001m, 0m, 0m));

        AbpAdmin.Collection.Ledger.CollectionLedgerPoster.ResolveCreditAmount(20m, 19.98m, 0.02m).ShouldBe(19.98m);
        AbpAdmin.Collection.Ledger.CollectionLedgerPoster.ResolveCreditAmount(20m, null, null).ShouldBe(20m);
        AbpAdmin.Collection.Ledger.CollectionLedgerPoster.ResolveCreditAmount(20m, null, 0.02m).ShouldBe(19.98m);
    }

    private readonly List<IUnitOfWork> _openUows = new();

    private async Task RunWithAddressLockAsync(Guid addressId, Func<CollectionDbContext, Task>? beforeRelease,
        params Func<IServiceProvider, Task>[] contenders)
    {
        var running = new List<Task>();
        try
        {
            using var barrier = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
            var db = await GetCollectionDbAsync();
            var identity = addressId.ToString("D");
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtext('Collection:DepositSweepQueue'), hashtext({identity}))");

            foreach (var contender in contenders)
            {
                running.Add(RunInNewScopeAsync(contender));
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (await db.Database.SqlQuery<int>($"""
                    SELECT count(*)::int AS "Value" FROM pg_locks
                    WHERE locktype = 'advisory' AND NOT granted AND objsubid = 2
                      AND classid::bigint = (hashtext('Collection:DepositSweepQueue')::bigint & 4294967295)
                      AND objid::bigint = (hashtext({identity})::bigint & 4294967295)
                    """).SingleAsync(deadline.Token) < running.Count)
                {
                    await Task.Delay(25, deadline.Token);
                }
            }

            if (beforeRelease is not null)
            {
                await beforeRelease(db);
            }

            await barrier.CompleteAsync();
        }
        finally
        {
            await Task.WhenAll(running).WaitAsync(TimeSpan.FromSeconds(15));
        }
    }

    private async Task RunInNewScopeAsync(Func<IServiceProvider, Task> action)
    {
        using var scope = ServiceProvider.CreateScope();
        await action(scope.ServiceProvider);
    }

    private async Task<CollectionDbContext> DbAsync()
    {
        var uowManager = GetRequiredService<IUnitOfWorkManager>();
        if (uowManager.Current != null)
        {
            return await GetCollectionDbAsync();
        }

        var uow = uowManager.Begin();
        _openUows.Add(uow);
        return await GetCollectionDbAsync();
    }

    void IDisposable.Dispose()
    {
        foreach (var uow in _openUows)
        {
            try
            {
                uow.CompleteAsync().GetAwaiter().GetResult();
                uow.Dispose();
            }
            catch
            {
            }
        }

        _openUows.Clear();

        base.Dispose();
    }

    private async Task<Guid> SeedOrderAsync(
        Guid networkId, ColToken token, string address, decimal amount,
        Guid? addressId = null, DepositOrderStatus? status = null, long blockNumber = 120,
        Guid? userId = null)
    {
        addressId ??= await SeedWatchedAddressAsync(await DbAsync(), networkId, address);
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var order = new ColDepositOrder(TestGuid.Next())
        {
            NetworkId = networkId, TokenId = token.Id, UserId = userId ?? User1, AddressId = addressId.Value,
            ToAddress = address, FromAddress = "0xfrom",
            TxHash = "0xseed-" + Guid.NewGuid().ToString("N"), LogIndex = Random.Shared.Next(0, 200),
            RawAmount = "0", Amount = amount, BlockNumber = blockNumber,
            Status = status ?? DepositOrderStatus.PendingConfirm, CreationTime = TestClock.Now,
        };
        await dbContext.DepositOrders.AddAsync(order);
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
        return order.Id;
    }

    private async Task<Guid> ActivateAsync(ColNetwork network, ColToken token, FakeChainGateway gateway, Guid orderId)
    {
        var order = await ReadOrderAsync(orderId);
        if (!gateway.TokenBalances.ContainsKey(token.ContractAddress + ":" + order.ToAddress))
        {
            gateway.SeedTokenBalance(token, order.ToAddress, order.Amount ?? 0m);
        }

        await NewScanManager().RunTokenRoundAsync(network, token, gateway, 12, 50, 2000,
            TimeSpan.FromMinutes(10), 0.9m, CancellationToken.None);
        var manager = NewSweepManager();
        await manager.RunTokenRoundAsync(network, token, gateway, 12, null, 0.005m,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m, CancellationToken.None);
        return (await DbAsync()).SweepTasks.Single(t => t.TokenId == token.Id).Id;
    }

    private async Task<List<ColDepositOrder>> ReadOrdersAsync(Guid tokenId)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var result = await dbContext.DepositOrders.AsNoTracking().Where(o => o.TokenId == tokenId).ToListAsync();
        await uow.CompleteAsync();
        return result;
    }

    private async Task<ColDepositOrder> ReadOrderAsync(Guid id)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var result = await dbContext.DepositOrders.AsNoTracking().SingleAsync(o => o.Id == id);
        await uow.CompleteAsync();
        return result;
    }

    private async Task<ColToken> ReadTokenAsync(Guid id)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var result = await dbContext.Tokens.AsNoTracking().SingleAsync(t => t.Id == id);
        await uow.CompleteAsync();
        return result;
    }

    private static class TestGuid
    {
        public static Guid Next() => Guid.NewGuid();
    }

    private static class TestClock
    {
        public static DateTime Now => DateTime.Now;
    }
}

public class FakeChainGateway : IBscChainGateway
{
    private readonly Dictionary<string, (string To, string DataHex, long Nonce, BigInteger GasPriceWei)> _prepared = new();
    private int _nextTransactionNumber;

    public Dictionary<string, List<TokenTransferLog>> Logs { get; } = new();
    public Func<string, string, long, Task>? AfterBroadcast { get; set; }
    public string? SimulatedSweepSender { get; set; }

    public decimal GasPriceGwei { get; set; } = 1m;
    public long? LatestTxCountSeed { get; set; }
    public Dictionary<string, BigInteger> TxGasPrices { get; } = new();
    public Dictionary<string, BigInteger> BroadcastGasPrices { get; } = new();
    public Func<string, string, string, ChainCallSimulationResult>? OnSimulateCall { get; set; }
    public Dictionary<string, string> AddressCodes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public BigInteger? ReceiptGasUsed { get; set; }
    public BigInteger? ReceiptEffectiveGasPriceWei { get; set; }

    public void SeedTokenBalance(ColToken token, string address, decimal amount)
    {
        var raw = string.IsNullOrEmpty(SweepManager.ToRawHex(amount, token.Decimals))
            ? "0"
            : BigInteger.Parse("0" + SweepManager.ToRawHex(amount, token.Decimals), System.Globalization.NumberStyles.HexNumber)
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
        TokenBalances[token.ContractAddress + ":" + address] = raw;
    }

    public long Head { get; set; }

    public int TruncateThreshold { get; set; } = int.MaxValue;

    public string? ThrowOnContract { get; set; }

    public bool HasReceipt { get; set; }
    public HashSet<string>? ReceiptHashes { get; set; }
    public HashSet<string>? ShallowReceiptHashes { get; set; }
    public HashSet<string> IncompleteReceiptLogHashes { get; } = new();
    public List<string> ReceiptLogReads { get; } = new();

    public bool ReceiptConfirmationsMet { get; set; }

    public int? ReceiptStatusOverride { get; set; }
    public Func<string, Task>? BeforeReceiptRead { get; set; }
    public Func<string, CancellationToken, Task>? BeforeCancellableReceiptRead { get; set; }
    public Func<Task>? BeforeSend { get; set; }
    public List<string> AddressTransferReads { get; } = new();

    public Dictionary<string, decimal> BnbBalances { get; } = new();

    public List<(string To, string DataHex, long Nonce, string Hash)> Broadcasts { get; } = new();

    public int BroadcastCount { get; private set; }

    public FakeChainGateway(long head)
    {
        Head = head;
    }

    public Task<long> GetLatestBlockNumberAsync(CancellationToken ct = default) => Task.FromResult(Head);

    public Task<(IReadOnlyList<TokenTransferLog> Logs, bool Complete)> GetTransferLogsAsync(
        string contractAddress, long fromBlock, long toBlock, CancellationToken ct = default)
    {
        if (contractAddress == ThrowOnContract)
        {
            throw new ChainRpcException("simulated channel failure");
        }

        var logs = Logs.TryGetValue(contractAddress, out var list)
            ? list.Where(l => l.BlockNumber >= fromBlock && l.BlockNumber <= toBlock).ToList()
            : new List<TokenTransferLog>();
        if (SimulatedSweepSender is { } sender && HasReceipt && (ReceiptStatusOverride ?? 1) == 1)
        {
            foreach (var broadcast in Broadcasts)
            {
                var receiptBlock = ReceiptBlock(broadcast.Hash);
                if (broadcast.To != contractAddress || broadcast.DataHex.Length != 138
                    || (ReceiptHashes != null && !ReceiptHashes.Contains(broadcast.Hash))
                    || receiptBlock < fromBlock || receiptBlock > toBlock)
                {
                    continue;
                }

                var encodedAddress = broadcast.DataHex.Substring(10, 64).TrimStart('0');
                var address = encodedAddress == "vault" ? "0xvault" : "0x" + encodedAddress.PadLeft(40, '0');
                var amount = System.Numerics.BigInteger.Parse("0" + broadcast.DataHex.Substring(74), System.Globalization.NumberStyles.HexNumber);
                logs.Add(new TokenTransferLog(broadcast.Hash, 0, sender, address, amount.ToString(), receiptBlock));
            }
        }
        var complete = TruncateThreshold == int.MaxValue || logs.Count < TruncateThreshold;
        return Task.FromResult<(IReadOnlyList<TokenTransferLog>, bool)>((logs, complete));
    }

    public Task<AddressTransferPage> GetTransfersForAddressAsync(
        string contractAddress, string address, long fromBlock, long toBlock, int page, int pageSize,
        CancellationToken ct = default)
    {
        AddressTransferReads.Add(address);
        if (contractAddress == ThrowOnContract)
        {
            throw new ChainRpcException("simulated channel failure");
        }

        var window = Logs.TryGetValue(contractAddress, out var list)
            ? list.Where(l => l.BlockNumber >= fromBlock && l.BlockNumber <= toBlock).ToList()
            : new List<TokenTransferLog>();
        if (PageSizeOverlap && page > 1 && window.Count > 0)
        {
            var start = (page - 1) * pageSize - 1;
            if (start >= window.Count)
            {
                return Task.FromResult(new AddressTransferPage(new List<TokenTransferLog>(), false));
            }
            var slice = window.Skip(start).Take(pageSize + 1).ToList();
            return Task.FromResult(new AddressTransferPage(slice, start + slice.Count < window.Count));
        }
        var hasMore = window.Count > 0 && TruncateThreshold != int.MaxValue && window.Count >= TruncateThreshold;
        if (!hasMore)
        {
            var slice = window.Skip((page - 1) * pageSize).Take(pageSize).ToList();
            return Task.FromResult(new AddressTransferPage(slice, false));
        }
        return Task.FromResult(new AddressTransferPage(window, true));
    }

    public async Task<(IReadOnlyList<TokenTransferLog> Logs, bool Complete)> GetFilteredTransferLogsAsync(
        string contractAddress, string? fromAddress, string? toAddress, long fromBlock, long toBlock,
        CancellationToken ct = default)
    {
        if (PageSizeOverlap)
        {
            return (Array.Empty<TokenTransferLog>(), false);
        }

        var (logs, complete) = await GetTransferLogsAsync(contractAddress, fromBlock, toBlock, ct);
        var filtered = logs.Where(l =>
                (fromAddress == null || string.Equals(l.From, fromAddress, StringComparison.OrdinalIgnoreCase))
                && (toAddress == null || string.Equals(l.To, toAddress, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return (filtered, complete);
    }

    public bool PageSizeOverlap { get; set; }

    public Dictionary<string, string> TokenBalances { get; } = new();

    public Task<string> GetTokenBalanceRawAsync(string contractAddress, string address, CancellationToken ct = default)
        => Task.FromResult(TokenBalances.TryGetValue(contractAddress + ":" + address, out var raw) ? raw : "0");

    public Func<long, Task<string>>? ReadVaultAtBlock { get; set; }

    public Task<string> GetTokenBalanceRawAtBlockAsync(string contractAddress, string address, long block, CancellationToken ct = default)
        => ReadVaultAtBlock?.Invoke(block) ?? GetTokenBalanceRawAsync(contractAddress, address, ct);

    public Task<decimal> GetBnbBalanceAsync(string address, CancellationToken ct = default)
        => Task.FromResult(BnbBalances.TryGetValue(address, out var b) ? b : 1m);

    public long TxCountSeed { get; set; }

    public long? ConfirmedTxCount { get; set; }

    public Task<long?> GetTransactionCountAtBlockAsync(string address, long block, CancellationToken ct = default)
        => Task.FromResult(ConfirmedTxCount);

    public Task<long> GetTransactionCountAsync(string address, CancellationToken ct = default)
        => Task.FromResult(TxCountSeed);

    public Task<long> GetTransactionCountLatestAsync(string address, CancellationToken ct = default)
        => Task.FromResult(LatestTxCountSeed ?? TxCountSeed);

    public Task<BigInteger?> GetTransactionGasPriceWeiAsync(string txHash, CancellationToken ct = default)
        => Task.FromResult(TxGasPrices.TryGetValue(txHash, out var wei) ? wei : (BigInteger?)null);

    public Task<ChainCallSimulationResult> SimulateCallAsync(
        string from, string to, string dataHex, CancellationToken ct = default)
        => Task.FromResult(OnSimulateCall?.Invoke(from, to, dataHex) ?? ChainCallSimulationResult.Succeeded);

    public async Task<TransactionReceipt> GetTransactionReceiptAsync(string txHash, CancellationToken ct = default)
    {
        if (BeforeReceiptRead != null)
        {
            await BeforeReceiptRead(txHash);
        }

        if (BeforeCancellableReceiptRead != null)
        {
            await BeforeCancellableReceiptRead(txHash, ct);
        }

        return HasReceipt && (ReceiptHashes == null || ReceiptHashes.Contains(txHash))
            ? new TransactionReceipt(txHash, ReceiptBlock(txHash), ReceiptStatusOverride ?? 1, ReceiptGasUsed, ReceiptEffectiveGasPriceWei)
            : new TransactionReceipt(txHash, null, null);
    }

    private long ReceiptBlock(string txHash) =>
        ReceiptConfirmationsMet && ShallowReceiptHashes?.Contains(txHash) != true ? 400L : 495L;

    public Task<(IReadOnlyList<TokenTransferLog> Logs, bool Complete)> GetReceiptTransferLogsAsync(
        string txHash, string contractAddress, long block, CancellationToken ct = default)
    {
        ReceiptLogReads.Add(txHash);
        if (IncompleteReceiptLogHashes.Contains(txHash))
        {
            return Task.FromResult<(IReadOnlyList<TokenTransferLog>, bool)>(([], false));
        }

        return GetTransferLogsAsync(contractAddress, block, block, ct);
    }

    public Task<SignedChainTransaction> PrepareTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        CancellationToken ct = default)
        => PrepareTransactionAsync(privateKey, to, dataHex, valueWei, chainId, nonce, gasPriceWei: null, ct);

    public Task<SignedChainTransaction> PrepareTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        BigInteger? gasPriceWei, CancellationToken ct = default)
    {
        var hash = "0xfake-" + ++_nextTransactionNumber;
        var effectiveGasWei = gasPriceWei ?? BscGasPricePolicy.GweiToWei(GasPriceGwei);
        _prepared.Add(hash, (to, dataHex, nonce, effectiveGasWei));
        TxGasPrices[hash] = effectiveGasWei;
        return Task.FromResult(new SignedChainTransaction(hash, RawHex: hash, GasPriceWei: effectiveGasWei,
            GasLimit: string.IsNullOrEmpty(dataHex) ? BscGasPricePolicy.NativeTransferGasLimit : BscGasPricePolicy.Erc20TransferGasLimit));
    }

    public async Task BroadcastTransactionAsync(SignedChainTransaction transaction, CancellationToken ct = default)
    {
        if (BeforeSend is not null)
        {
            await BeforeSend();
        }

        var (to, dataHex, nonce, gasPriceWei) = _prepared[transaction.Hash];
        BroadcastCount++;
        Broadcasts.Add((to, dataHex, nonce, transaction.Hash));
        BroadcastGasPrices[transaction.Hash] = gasPriceWei;
        if (AfterBroadcast != null)
        {
            await AfterBroadcast(to, dataHex, nonce);
        }
    }

    public async Task<string> SendTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        CancellationToken ct = default)
        => await SendTransactionAsync(privateKey, to, dataHex, valueWei, chainId, nonce, gasPriceWei: null, ct);

    public async Task<string> SendTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        BigInteger? gasPriceWei, CancellationToken ct = default)
    {
        var signed = await PrepareTransactionAsync(privateKey, to, dataHex, valueWei, chainId, nonce, gasPriceWei, ct);
        await BroadcastTransactionAsync(signed, ct);
        return signed.Hash;
    }

    public Task<decimal> GetGasPriceGweiAsync(CancellationToken ct = default) => Task.FromResult(GasPriceGwei);

    public Task<BigInteger> GetGasPriceWeiAsync(CancellationToken ct = default)
        => Task.FromResult(BscGasPricePolicy.GweiToWei(GasPriceGwei));

    public Task<string> GetCodeAsync(string address, CancellationToken ct = default)
        => Task.FromResult(AddressCodes.TryGetValue(address, out var code) ? code : "0x");

    public System.Collections.Generic.Dictionary<string, long> TxNonces { get; } = new();
    public Dictionary<string, string> TxSenders { get; } = new();

    public Task<long?> GetTransactionNonceAsync(string txHash, CancellationToken ct = default)
        => Task.FromResult(TxNonces.TryGetValue(txHash, out var n) ? n : (long?)null);

    public Task<long?> GetTransactionNonceForSenderAsync(string txHash, string sender, CancellationToken ct = default)
        => TxSenders.TryGetValue(txHash, out var actual) && string.Equals(actual, sender, StringComparison.OrdinalIgnoreCase)
            ? GetTransactionNonceAsync(txHash, ct)
            : Task.FromResult<long?>(null);
}
