using System;
using System.Collections.Generic;

namespace AbpAdmin.Ordering.Services.Dtos;

public class OrderDto
{
    public Guid Id { get; set; }

    public string OrderNo { get; set; } = default!;

    public Guid UserId { get; set; }
    public string? UserDisplayName { get; set; }

    public string OrderType { get; set; } = default!;

    public string Subject { get; set; } = default!;

    public string? Amount { get; set; }

    public string? Currency { get; set; }

    public string Status { get; set; } = default!;

    public string? PayChannel { get; set; }

    public string? PayAmount { get; set; }

    public string? PayCurrency { get; set; }

    public DateTime? PaidAt { get; set; }

    public string? ChannelTradeNo { get; set; }

    public string? PayNetwork { get; set; }

    public DateTime? FulfilledAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    public string? RefundedAmount { get; set; }

    public Guid? QuoteId { get; set; }

    public Guid? CollectionId { get; set; }

    public Guid? BalanceTxnId { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public string? CloseReason { get; set; }

    public bool PaymentAnomaly { get; set; }

    public DateTime CreationTime { get; set; }

    public List<OrderAnomalyLineDto>? AnomalyLines { get; set; }
}

public class OrderRefDto
{
    public Guid BalanceTxnId { get; set; }

    public Guid OrderId { get; set; }

    public string OrderNo { get; set; } = default!;
}

public class OrderAnomalyLineDto
{
    public Guid Id { get; set; }

    public string? Amount { get; set; }

    public string? Currency { get; set; }

    public Guid? CollectionId { get; set; }

    public string? ChannelTradeNo { get; set; }

    public string Note { get; set; } = default!;

    public DateTime CreationTime { get; set; }
}

public class CreateOrderInput
{
    public string Subject { get; set; } = default!;

    public string Amount { get; set; } = default!;
}

public class OrderListFilterDto
{
    public string? OrderType { get; set; }

    public string? Status { get; set; }

    public bool? HasAnomaly { get; set; }

    public Guid? UserId { get; set; }

    public Guid? BalanceTxnId { get; set; }

    public int SkipCount { get; set; }

    public int MaxResultCount { get; set; }
}

public class QuoteDto
{
    public Guid Id { get; set; }

    public Guid OrderId { get; set; }

    public string PayMethod { get; set; } = default!;

    public string PayCurrency { get; set; } = default!;

    public string PayAmount { get; set; } = default!;

    public string UsdCnyRate { get; set; } = default!;

    public string Status { get; set; } = default!;

    public DateTime ExpiresAt { get; set; }
}

public class StartPayResultDto
{
    public string Outcome { get; set; } = default!;

    public OrderDto Order { get; set; } = default!;

    public string? ChannelPayload { get; set; }

    public Guid? CollectionId { get; set; }
}

public class RecordManualRefundInput
{
    public string? Amount { get; set; }

    public string? Currency { get; set; }

    public string? LinkedRequestId { get; set; }

    public string Note { get; set; } = default!;
}
