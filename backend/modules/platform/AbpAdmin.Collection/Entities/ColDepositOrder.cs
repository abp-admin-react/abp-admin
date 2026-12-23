using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

public class ColDepositOrder : BasicAggregateRoot<Guid>
{
    public ColDepositOrder(Guid id)
        : base(id)
    {
    }

    protected ColDepositOrder()
    {
    }

    public Guid NetworkId { get; set; }

    public Guid TokenId { get; set; }

    public Guid UserId { get; set; }

    public Guid AddressId { get; set; }

    public string ToAddress { get; set; } = default!;

    public string FromAddress { get; set; } = default!;

    public string TxHash { get; set; } = default!;

    public int LogIndex { get; set; }

    public string RawAmount { get; set; } = default!;

    public decimal? Amount { get; set; }

    public decimal? Fee { get; set; }

    public decimal? ActualAmount { get; set; }

    public decimal? FeeRateSnapshot { get; set; }

    public long BlockNumber { get; set; }

    public DateTime? BlockTime { get; set; }

    public DepositOrderStatus Status { get; set; }

    public bool ManuallyReleased { get; set; }

    public Guid? SweepTaskId { get; set; }

    public DateTime CreationTime { get; set; }
}
