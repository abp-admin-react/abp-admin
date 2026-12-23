using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

public enum ChainTxPurpose
{
    SweepFuel = 1,
    SweepTransfer = 2,
    WithdrawPayout = 3,
    SponsorHeadSelfTransfer = 4,
}

public enum ChainTxAttemptStatus
{
    Signed = 0,
    Broadcasted = 1,
    Confirmed = 2,
    Reverted = 3,
    Replaced = 4,
    Rejected = 5,
}

public class ColChainTxAttempt : BasicAggregateRoot<Guid>
{
    public ColChainTxAttempt(Guid id)
        : base(id)
    {
    }

    protected ColChainTxAttempt()
    {
    }

    public Guid NetworkId { get; set; }

    public ChainTxPurpose Purpose { get; set; }

    public Guid? RefId { get; set; }

    public string SenderAddress { get; set; } = default!;

    public string ToAddress { get; set; } = default!;

    public long Nonce { get; set; }

    public int AttemptNo { get; set; }

    public string TxHash { get; set; } = default!;

    public string GasPriceWei { get; set; } = default!;

    public int GasLimit { get; set; }

    public string? RawSignedTx { get; set; }

    public ChainTxAttemptStatus Status { get; set; }

    public DateTime BroadcastAt { get; set; }

    public DateTime CreationTime { get; set; }
}
