using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

public class ColSweepTask : BasicAggregateRoot<Guid>
{
    public ColSweepTask(Guid id)
        : base(id)
    {
    }

    protected ColSweepTask()
    {
    }

    public Guid NetworkId { get; set; }

    public Guid TokenId { get; set; }

    public Guid UserId { get; set; }

    public Guid AddressId { get; set; }

    public string Address { get; set; } = default!;

    public int AddressIndex { get; set; }

    public decimal Amount { get; set; }

    public SweepTaskStatus Status { get; set; }

    public bool Retryable { get; set; }

    public string? FailReason { get; set; }

    public string? TxHash { get; set; }

    public string[]? PreviousTxHashes { get; set; }

    public string? BroadcastVaultAddress { get; set; }

    public long? NonceUsed { get; set; }

    public long? TxBlockNumber { get; set; }

    public string? GasTxHash { get; set; }

    public string? GasSignedTransaction { get; set; }

    public int ReceiptCursor { get; set; }

    public long? GasNonceUsed { get; set; }

    public int GasBumpSteps { get; set; }

    public int FuelBumpSteps { get; set; }

    public DateTime? GasBroadcastAt { get; set; }

    public string? GasTxGasPriceWei { get; set; }

    public string? SweepTxGasPriceWei { get; set; }

    public long? DiscoverCursorBlock { get; set; }

    public int PreflightDeficitCount { get; set; }

    public DateTime? BroadcastAt { get; set; }

    public DateTime StatusChangedAt { get; set; }

    public DateTime? LastProcessedAt { get; set; }

    public DateTime CreationTime { get; set; }
}
