using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

public class ColNetwork : BasicAggregateRoot<Guid>
{
    public ColNetwork(Guid id)
        : base(id)
    {
    }

    protected ColNetwork()
    {
    }

    public string Name { get; set; } = default!;

    public long ChainId { get; set; }

    public string? MnemonicCipher { get; set; }

    public int? LegacyAddressIndexHighWaterMark { get; set; }

    public string? RpcCipher { get; set; }

    public string? AnkrPlatformAuthKeyCipher { get; set; }

    public string? AnkrGroup { get; set; }

    public string? LegacyDepositRpcCipher { get; set; }

    public bool PreferManagedScanProviders { get; set; }

    public bool ScanBillingClaimPending { get; set; }


    public string? WithdrawVaultAddress { get; set; }


    public decimal DepositFeeRate { get; set; }

    public int? EstimatedArrivalMinutes { get; set; }

    internal bool IsBscMainnet => Name == CollectionConsts.BscNetworkName && ChainId == CollectionConsts.BscMainnetChainId;

    internal int? GetEstimatedArrivalMinutes() =>
        IsBscMainnet ? EstimatedArrivalMinutes ?? CollectionConsts.DefaultEstimatedArrivalMinutes : null;

    public decimal AutoCreditMaxAmount { get; set; }

    public string? WithdrawVaultKeyCipher { get; set; }

    /// <summary>节点可能静默截断 getLogs 结果。须使用实测或供应商声明的上限，未配置时禁止启用扫链，达到上限八成时不能推进游标。</summary>
    public int? NodeLogResultCap { get; set; }

    public DateTime? ScanHeartbeatAt { get; set; }

    public DateTime? SweepHeartbeatAt { get; set; }

    public long? LatestChainHead { get; set; }


    public DateTime? GasLowAlertedAt { get; set; }

    public DateTime? ScanBehindAlertedAt { get; set; }

    public DateTime? SweepStuckAlertedAt { get; set; }


    public long? SponsorWatchHeadNonce { get; set; }

    public DateTime? SponsorWatchStuckSince { get; set; }

    public DateTime? SponsorWatchLastSeenPendingAt { get; set; }

    public DateTime? SponsorWatchLastReplaceAt { get; set; }

    public int SponsorWatchReplaceAttempts { get; set; }

    public bool SponsorWatchGaveUp { get; set; }

    public DateTime? SponsorWatchGaveUpAt { get; set; }

    public DateTime CreationTime { get; set; }
}
