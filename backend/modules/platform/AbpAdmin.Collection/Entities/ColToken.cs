using System;
using AbpAdmin.Collection.Contracts;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

/// <summary>各币种独立推进游标。共用游标会让失败的币种跳过未读完的区块。</summary>
public class ColToken : BasicAggregateRoot<Guid>
{
    public ColToken(Guid id)
        : base(id)
    {
    }

    protected ColToken()
    {
    }

    public Guid NetworkId { get; set; }

    public string Symbol { get; set; } = default!;

    internal CollectionCurrency GetBalanceCurrency()
    {
        if (string.Equals(Symbol, "USDC", StringComparison.OrdinalIgnoreCase)) return CollectionCurrency.Usdc;
        if (string.Equals(Symbol, "USDT", StringComparison.OrdinalIgnoreCase)) return CollectionCurrency.Usdt;
        throw new InvalidOperationException("未知稳定币符号：" + Symbol);
    }

    public string ContractAddress { get; set; } = default!;

    public int Decimals { get; set; }

    public string MinDeposit { get; set; } = default!;

    public string? VaultAddress { get; set; }

    public long? LastScannedBlock { get; set; }

    public DateTime? LastScanAt { get; set; }

    public long? ScanReplayFromBlock { get; set; }

    public long? ScanReplayToBlock { get; set; }

    public string? LastScanProvider { get; set; }
    public DateTime? LastScanProviderAt { get; set; }
    public string? LastScanFailure { get; set; }

    public bool IsEnabled { get; set; }

    public DateTime CreationTime { get; set; }
}
