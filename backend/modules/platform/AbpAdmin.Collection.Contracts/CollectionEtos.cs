using System;

namespace AbpAdmin.Collection.Contracts;

[Serializable]
public class CollectionCompletedEto
{
    public Guid CollectionId { get; set; }

    public string CollectionNo { get; set; } = default!;

    public string BusinessType { get; set; } = default!;

    public Guid BusinessId { get; set; }

    public Guid UserId { get; set; }

    public CollectionChannel Channel { get; set; }

    public CollectionCurrency Currency { get; set; }

    public string Amount { get; set; } = default!;

    public DateTime CompletedAt { get; set; }

    public string? ChannelTradeNo { get; set; }
}

/// <summary>归集已确认且余额已入账。同一 BalanceTxnId 只能生成一笔已支付的充值订单，否则重复事件会造成重复记账。</summary>
[Serializable]
public class BalanceCreditedEto
{
    public string BusinessType { get; set; } = CollectionBusinessTypes.TopUp;

    public Guid BusinessId { get; set; }

    public Guid BalanceTxnId { get; set; }

    public Guid UserId { get; set; }

    public CollectionCurrency Currency { get; set; }

    public string Amount { get; set; } = default!;

    public DateTime CompletedAt { get; set; }
}

/// <summary>扣款与支付状态须在同一工作单元提交后再发布。若订单仍待支付，只记录异常并交给补状态作业，避免重复扣款。</summary>
[Serializable]
public class BalanceDebitedEto
{
    public string BusinessType { get; set; } = default!;

    public Guid BusinessId { get; set; }

    public Guid BalanceTxnId { get; set; }

    public Guid UserId { get; set; }

    public CollectionCurrency Currency { get; set; }

    public string Amount { get; set; } = default!;

    public DateTime CompletedAt { get; set; }
}
