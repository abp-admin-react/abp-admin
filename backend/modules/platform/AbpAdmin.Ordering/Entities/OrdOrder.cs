using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Ordering.Entities;

public class OrdOrder : BasicAggregateRoot<Guid>
{
    public OrdOrder(Guid id)
        : base(id)
    {
    }

    protected OrdOrder()
    {
    }

    public string OrderNo { get; set; } = default!;

    public Guid UserId { get; set; }

    public OrderType OrderType { get; set; }

    public string Subject { get; set; } = default!;

    public decimal? Amount { get; set; }

    public string? Currency { get; set; }

    public OrderStatus Status { get; set; }

    public OrderingPayChannel? PayChannel { get; set; }

    public decimal? PayAmount { get; set; }

    public AbpAdmin.Collection.Contracts.CollectionCurrency? PayCurrency { get; set; }

    public string? PayNetwork { get; set; }

    public DateTime? PaidAt { get; set; }

    public Guid? QuoteId { get; set; }

    public Guid? CollectionId { get; set; }

    public Guid? BalanceTxnId { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public OrderCloseReason? CloseReason { get; set; }

    public bool PaymentAnomaly { get; set; }

    public string? ChannelTradeNo { get; set; }

    public DateTime? FulfilledAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    public decimal? RefundedAmount { get; set; }

    public DateTime CreationTime { get; set; }
}

public class OrdQuote : BasicAggregateRoot<Guid>
{
    public OrdQuote(Guid id)
        : base(id)
    {
    }

    protected OrdQuote()
    {
    }

    public Guid OrderId { get; set; }

    public OrderingPayChannel PayMethod { get; set; }

    public AbpAdmin.Collection.Contracts.CollectionCurrency PayCurrency { get; set; }

    public decimal PayAmount { get; set; }

    public decimal UsdCnyRate { get; set; }

    public QuoteStatus Status { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime CreationTime { get; set; }
}

public class OrdPaymentAnomalyLine : Entity<Guid>
{
    public OrdPaymentAnomalyLine(Guid id)
        : base(id)
    {
    }

    protected OrdPaymentAnomalyLine()
    {
    }

    public Guid OrderId { get; set; }

    public decimal? Amount { get; set; }

    public AbpAdmin.Collection.Contracts.CollectionCurrency? Currency { get; set; }

    public Guid? CollectionId { get; set; }

    public string? ChannelTradeNo { get; set; }

    public string Note { get; set; } = default!;

    public DateTime CreationTime { get; set; }
}
