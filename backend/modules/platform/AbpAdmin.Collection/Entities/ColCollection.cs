using System;
using AbpAdmin.Collection.Contracts;

namespace AbpAdmin.Collection.Entities;

/// <summary>收款流水不允许软删除，否则对账会漏单。表没有租户列，入口必须阻止租户访问。</summary>
public class ColCollection : Volo.Abp.Domain.Entities.BasicAggregateRoot<Guid>
{
    public ColCollection(Guid id)
        : base(id)
    {
    }

    protected ColCollection()
    {
    }

    public string CollectionNo { get; set; } = default!;

    public Guid UserId { get; set; }

    public string BusinessType { get; set; } = default!;

    public Guid BusinessId { get; set; }

    public CollectionChannel Channel { get; set; }

    public string? MerchantAccountId { get; set; }

    public CollectionCurrency Currency { get; set; }

    public decimal Amount { get; set; }

    public CollectionStatus Status { get; set; }

    public string? StatusNote { get; set; }

    public bool ChannelResultUnknown { get; set; }

    public bool ChannelOrderCreated { get; set; }

    public bool CloseRequested { get; set; }

    public Guid? ChannelCreateLeaseId { get; set; }

    public DateTime? ChannelCreateLeaseUntil { get; set; }

    public bool ChannelPaymentMismatch { get; set; }

    public DateTime? NextChannelQueryAt { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public string? ChannelTradeNo { get; set; }

    public string? ChannelPayload { get; set; }

    public DateTime? CompletedAt { get; set; }

    public DateTime CreationTime { get; set; }
}
