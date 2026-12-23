using System;
using AbpAdmin.Collection.Contracts;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

/// <summary>
/// 余额按用户和币种唯一，没有租户列，向租户开放会暴露宿主余额。
/// 扣款只检查可用余额，金库核对须合并可用和冻结两项负债，否则会漏算在途提现。
/// </summary>
public class ColBalance : BasicAggregateRoot<Guid>
{
    public ColBalance(Guid id)
        : base(id)
    {
    }

    protected ColBalance()
    {
    }

    public Guid UserId { get; set; }

    public CollectionCurrency Currency { get; set; }

    public decimal Balance { get; set; }

    public decimal Frozen { get; set; }

    /// <summary>版本号为管理端并发编辑预留。扣款通过余额条件更新，依赖此列会与实际扣款不同步。</summary>
    public int Version { get; set; }

    public DateTime UpdatedAt { get; set; }
}
