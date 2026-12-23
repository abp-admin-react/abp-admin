using System;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Chain;
using AbpAdmin.Collection.Entities;
using Volo.Abp.Security.Encryption;
using Volo.Abp.Uow;

namespace AbpAdmin.Collection;

public abstract class SweepTestBase(string networkPrefix, decimal fuelLimit) : CollectionTestBase
{
    protected const string Mnemonic = "test test test test test test test test test test test test";
    protected const string MasterKey = "test-master-key";
    protected const string UsdtContract = "0x55d398326f99059fF775485246999027B3197955";

    protected SweepManager NewSweepManager() => GetRequiredService<SweepManager>().WithMasterKey(MasterKey);

    protected async Task<(ColNetwork Network, ColToken Token, string GasAddress)> SeedNetworkAsync()
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
        var db = await GetCollectionDbAsync();
        var encryptor = GetRequiredService<IStringEncryptionService>();
        var cipher = HdKeyService.Protect(Mnemonic, MasterKey, encryptor);
        var gasAddress = HdKeyService.DeriveAddress(Mnemonic, HdKeyService.GasAddressIndex).ToLowerInvariant();
        var network = new ColNetwork(Guid.NewGuid())
        {
            Name = networkPrefix + Guid.NewGuid().ToString("N")[..8],
            ChainId = 56,
            NodeLogResultCap = 100,
            AutoCreditMaxAmount = 5000m,
            RpcCipher = "x",
            MnemonicCipher = cipher,
            CreationTime = DateTime.UtcNow,
        };
        var token = new ColToken(Guid.NewGuid())
        {
            NetworkId = network.Id,
            Symbol = "USDT",
            ContractAddress = UsdtContract.ToLowerInvariant(),
            Decimals = 18,
            MinDeposit = "10",
            IsEnabled = true,
            LastScannedBlock = 100,
            VaultAddress = "0x" + new string('v', 40),
            CreationTime = DateTime.UtcNow,
        };
        await db.Networks.AddAsync(network);
        await db.Tokens.AddAsync(token);
        await db.SaveChangesAsync();
        await uow.CompleteAsync();
        return (network, token, gasAddress);
    }

    protected async Task<(Guid TaskId, Guid OrderId, Guid AddressId, string Watched)> SeedQueuedTaskAsync(
        ColNetwork network, ColToken token, decimal amount, int addressIndex = 2, long depositBlock = 120)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
        var db = await GetCollectionDbAsync();
        var userId = Guid.NewGuid();
        var addressId = Guid.NewGuid();
        var watched = ("0x" + Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..8]).ToLowerInvariant();
        var taskId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        await db.DepositAddresses.AddAsync(new ColDepositAddress(addressId)
        {
            UserId = userId,
            NetworkId = network.Id,
            Address = watched,
            AddressIndex = addressIndex,
            CreationTime = DateTime.UtcNow,
        });
        await db.SweepTasks.AddAsync(new ColSweepTask(taskId)
        {
            NetworkId = network.Id,
            TokenId = token.Id,
            UserId = userId,
            AddressId = addressId,
            Address = watched,
            AddressIndex = addressIndex,
            Amount = amount,
            Status = SweepTaskStatus.Queued,
            StatusChangedAt = DateTime.UtcNow,
            CreationTime = DateTime.UtcNow,
        });
        await db.DepositOrders.AddAsync(new ColDepositOrder(orderId)
        {
            NetworkId = network.Id,
            TokenId = token.Id,
            UserId = userId,
            AddressId = addressId,
            ToAddress = watched,
            FromAddress = "0x" + new string('9', 40),
            TxHash = "0x" + Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            LogIndex = 0,
            RawAmount = "20000000000000000000",
            Amount = amount,
            Fee = 0m,
            ActualAmount = amount,
            BlockNumber = depositBlock,
            Status = DepositOrderStatus.Confirmed,
            SweepTaskId = taskId,
            CreationTime = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        await uow.CompleteAsync();
        return (taskId, orderId, addressId, watched);
    }

    protected Task RunRoundAsync(ColNetwork network, ColToken token, IBscChainGateway gateway)
        => NewSweepManager().RunTokenRoundAsync(
            network, token, gateway, 12, null, fuelLimit,
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(120), 0.02m,
            CancellationToken.None);

    protected sealed class OffsetClock(DateTime initialUtc) : Volo.Abp.Timing.IClock
    {
        public DateTime UtcNow { get; set; } = initialUtc;
        public DateTime Now => UtcNow;
        public DateTimeKind Kind => DateTimeKind.Utc;
        public bool SupportsMultipleTimezone => true;
        public DateTime Normalize(DateTime dateTime) => dateTime;
        public DateTime ConvertToUserTime(DateTime dateTime) => dateTime;
        public DateTimeOffset ConvertToUserTime(DateTimeOffset dateTimeOffset) => dateTimeOffset;
        public DateTime ConvertToUtc(DateTime dateTime) => dateTime.Kind == DateTimeKind.Utc ? dateTime : DateTime.SpecifyKind(dateTime, DateTimeKind.Utc);
    }
}
