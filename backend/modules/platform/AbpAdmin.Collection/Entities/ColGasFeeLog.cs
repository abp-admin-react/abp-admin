using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

public class ColGasFeeLog : BasicAggregateRoot<Guid>
{
    public ColGasFeeLog(Guid id)
        : base(id)
    {
    }

    protected ColGasFeeLog()
    {
    }

    public Guid NetworkId { get; set; }

    public ChainTxPurpose Purpose { get; set; }

    public Guid? RefId { get; set; }

    public string TxHash { get; set; } = default!;

    public string SenderAddress { get; set; } = default!;

    public long? BlockNumber { get; set; }

    public long GasUsed { get; set; }

    public string EffectiveGasPriceWei { get; set; } = default!;

    public decimal FeeBnb { get; set; }

    public DateTime CreationTime { get; set; }
}
