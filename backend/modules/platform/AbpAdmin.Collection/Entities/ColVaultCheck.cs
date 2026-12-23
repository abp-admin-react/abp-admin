using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

public enum VaultReconciliationStatus
{
    Legacy = 0,
    Balanced,
    Surplus,
    TimingDifference,
    Shortfall,
    Inconclusive,
}

public class ColVaultCheck : BasicAggregateRoot<Guid>
{
    public ColVaultCheck(Guid id)
        : base(id)
    {
    }

    protected ColVaultCheck()
    {
    }

    public Guid NetworkId { get; set; }

    public Guid TokenId { get; set; }

    public string Symbol { get; set; } = default!;

    public string RawVaultAmount { get; set; } = default!;

    public decimal VaultBalance { get; set; }

    public decimal UserTotal { get; set; }

    public decimal Difference { get; set; }

    public VaultReconciliationStatus ReconciliationStatus { get; set; }
    public long? ReferenceBlock { get; set; }
    public string? ReferenceVaultAddress { get; set; }
    public decimal? PendingCredit { get; set; }
    public decimal? PostedAfterBlock { get; set; }
    public decimal? ReconciledDifference { get; set; }

    public DateTime CheckedAt { get; set; }
}
