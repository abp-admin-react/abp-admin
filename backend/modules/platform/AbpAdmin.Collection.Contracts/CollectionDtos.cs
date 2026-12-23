using System;
using System.Collections.Generic;

namespace AbpAdmin.Collection.Contracts;

public class CollectionDto
{
    public Guid Id { get; set; }

    public string CollectionNo { get; set; } = default!;

    public string BusinessType { get; set; } = default!;

    public Guid BusinessId { get; set; }

    public Guid UserId { get; set; }

    public CollectionChannel Channel { get; set; }

    public CollectionCurrency Currency { get; set; }

    public string Amount { get; set; } = default!;

    public CollectionStatus Status { get; set; }

    public string? StatusNote { get; set; }

    public bool ChannelResultUnknown { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public string? ChannelPayload { get; set; }

    public string? ChannelTradeNo { get; set; }

    public DateTime? CompletedAt { get; set; }
}

public class CreateCollectionInput
{
    public string BusinessType { get; set; } = default!;

    public Guid BusinessId { get; set; }

    public Guid UserId { get; set; }

    public CollectionChannel Channel { get; set; }

    public CollectionCurrency Currency { get; set; }

    public string Amount { get; set; } = default!;

    public DateTime ExpiresAt { get; set; }
}

/// <summary>取消和渠道到账可能并发。调用方须检查返回状态，不能假定取消请求一定关单。</summary>
public class CancelCollectionResult
{
    public CollectionDto Collection { get; set; } = default!;
}

public class DebitBalanceInput
{
    public string BusinessType { get; set; } = default!;

    public Guid BusinessId { get; set; }

    public Guid UserId { get; set; }

    public CollectionCurrency Currency { get; set; }

    public string Amount { get; set; } = default!;
}

public class DebitBalanceResult
{
    public Guid BalanceTxnId { get; set; }
}

public class DebitDto
{
    public Guid BalanceTxnId { get; set; }

    public string BusinessType { get; set; } = default!;

    public Guid BusinessId { get; set; }

    public Guid UserId { get; set; }

    public CollectionCurrency Currency { get; set; }

    public string Amount { get; set; } = default!;
}

public class CreditedTxnDto
{
    public long Seq { get; set; }

    public Guid BalanceTxnId { get; set; }

    public Guid UserId { get; set; }

    public CollectionCurrency Currency { get; set; }

    public string Amount { get; set; } = default!;

    public DateTime CreditedAt { get; set; }
}

public class ListCreditedTxnsResult
{
    public List<CreditedTxnDto> Items { get; set; } = [];

    public long Cursor { get; set; }

    public long RescanBeforeSeq { get; set; }
}

public class DepositAddressDto
{
    public Guid UserId { get; set; }

    public string Address { get; set; } = default!;

    public bool DepositEnabled { get; set; }

    public string? Notice { get; set; }

    public int? EstimatedArrivalMinutes { get; set; }
}
