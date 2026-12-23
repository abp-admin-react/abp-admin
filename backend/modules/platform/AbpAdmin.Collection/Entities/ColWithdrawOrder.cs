using System;
using AbpAdmin.Collection.Contracts;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

public class ColWithdrawOrder : BasicAggregateRoot<Guid>
{
    public ColWithdrawOrder(Guid id)
        : base(id)
    {
    }

    protected ColWithdrawOrder()
    {
    }

    public Guid UserId { get; set; }

    public CollectionCurrency Currency { get; set; }

    public string NetworkName { get; set; } = default!;

    public string ToAddress { get; set; } = default!;

    public decimal Amount { get; set; }

    public decimal Fee { get; set; }

    public decimal ActualAmount { get; set; }

    public decimal FeeRate { get; set; }

    public WithdrawStatus Status { get; set; }

    public string? TxHash { get; set; }

    public long? NonceUsed { get; set; }

    public string? BroadcastSenderAddress { get; set; }

    public DateTime? BroadcastAt { get; set; }

    public int RetryCount { get; set; }

    public string? FailReason { get; set; }

    public Guid? AuditUserId { get; set; }

    public string? AuditRemark { get; set; }

    public DateTime? AuditTime { get; set; }

    public DateTime? CompleteTime { get; set; }

    public DateTime StatusChangedAt { get; set; }

    public DateTime CreationTime { get; set; }
}
