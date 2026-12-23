using System;
using AbpAdmin.Collection.Contracts;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

public class ColWalletRefund : BasicAggregateRoot<Guid>
{
    public ColWalletRefund(Guid id)
        : base(id)
    {
    }

    protected ColWalletRefund()
    {
    }

    public Guid OriginalDebitTxnId { get; set; }

    public string RequestId { get; set; } = default!;

    public Guid UserId { get; set; }

    public CollectionCurrency Currency { get; set; }

    public decimal Amount { get; set; }

    public WalletRefundStatus Status { get; set; }

    public Guid? BalanceTxnId { get; set; }

    public DateTime CreationTime { get; set; }
}

public enum WalletRefundStatus
{
    PendingVerification = 0,
    VerifiedExternal = 1,
    Succeeded = 2,
}
