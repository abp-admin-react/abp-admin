using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

public enum HotWalletDirection
{
    Out = 0,
    In = 1,
    Self = 2,
}

public enum HotWalletTxnStatus
{
    Matched = 0,

    ExternalIn = 1,

    Anomaly = 2,

    Acked = 3,
}

public class ColHotWalletTxn : BasicAggregateRoot<Guid>
{
    public ColHotWalletTxn(Guid id)
        : base(id)
    {
    }

    protected ColHotWalletTxn()
    {
    }

    public Guid NetworkId { get; set; }

    public Guid TokenId { get; set; }

    public string Symbol { get; set; } = default!;

    public string TxHash { get; set; } = default!;

    public int LogIndex { get; set; }

    public string From { get; set; } = default!;

    public string To { get; set; } = default!;

    public HotWalletDirection Direction { get; set; }

    public string RawAmount { get; set; } = default!;

    public decimal? Amount { get; set; }

    public long BlockNumber { get; set; }

    public HotWalletTxnStatus Status { get; set; }

    public Guid? MatchedWithdrawId { get; set; }

    public string? AckedBy { get; set; }

    public DateTime? AckedAt { get; set; }

    public string? AckNote { get; set; }

    public DateTime CreationTime { get; set; }
}

public class ColHotWalletWatchState : BasicAggregateRoot<Guid>
{
    public ColHotWalletWatchState(Guid id)
        : base(id)
    {
    }

    protected ColHotWalletWatchState()
    {
    }

    public Guid NetworkId { get; set; }

    public Guid TokenId { get; set; }

    public string Symbol { get; set; } = default!;

    public long? LastScannedBlock { get; set; }

    public DateTime? LastScanAt { get; set; }

    public string? LastError { get; set; }

    public string? LastCheckpointWalletAddress { get; set; }

    public string? LastCheckpointBalanceRaw { get; set; }

    public long? LastCheckpointBlock { get; set; }

    public DateTime? LastCheckpointAt { get; set; }

    public DateTime CreationTime { get; set; }

    public DateTime? UpdatedAt { get; set; }
}
