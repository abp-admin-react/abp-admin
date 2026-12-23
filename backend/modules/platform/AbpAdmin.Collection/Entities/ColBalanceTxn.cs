using System;
using AbpAdmin.Collection.Contracts;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

// 外部约束：PostgreSQL 在插入时分配 Seq，提交顺序可能相反。修改风险：仅按递增序号查询而不重扫近七天会漏掉迟交的充值。
public class ColBalanceTxn : BasicAggregateRoot<Guid>
{
    public ColBalanceTxn(Guid id)
        : base(id)
    {
    }

    protected ColBalanceTxn()
    {
    }

    public long Seq { get; private set; }

    public Guid UserId { get; set; }

    public CollectionCurrency Currency { get; set; }

    public string Action { get; set; } = default!;

    public decimal Amount { get; set; }

    public decimal BalanceAfter { get; set; }

    public string IdempotencyKey { get; set; } = default!;

    public string? BusinessType { get; set; }

    public Guid? BusinessId { get; set; }

    public Guid? RefTxnId { get; set; }

    public DateTime? ReversedAt { get; set; }

    public DateTime CreationTime { get; set; }
}
