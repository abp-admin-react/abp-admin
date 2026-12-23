using System;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;

namespace AbpAdmin.Collection.Channels;

/// <summary>渠道 HTTP 必须在数据库事务外执行。将微信、支付宝或 Stripe 的网络等待放入事务会延长持锁时间。</summary>
public interface ICollectionChannelGateway
{
    CollectionChannel Channel { get; }

    string MerchantAccountId { get; }

    Task<ChannelCreateResult> CreateAsync(ChannelCreateRequest request, CancellationToken cancellationToken = default);

    Task<ChannelQueryResult> QueryAsync(ChannelQueryRequest request, CancellationToken cancellationToken = default);

    Task<ChannelCloseResult> CloseAsync(ChannelCloseRequest request, CancellationToken cancellationToken = default);
}

public record ChannelCreateRequest(
    Guid CollectionId,
    string CollectionNo,
    decimal Amount,
    CollectionCurrency Currency,
    DateTime ExpiresAt);

public record ChannelCreateResult(
    bool Succeeded,
    bool Unknown = false,
    string? TradeNo = null,
    string? Payload = null,
    string? FailureNote = null);

public record ChannelCloseRequest(
    Guid CollectionId,
    string CollectionNo,
    string? TradeNo,
    decimal Amount,
    CollectionCurrency Currency);

public record ChannelQueryRequest(Guid CollectionId, string CollectionNo, string? TradeNo);

public enum ChannelQueryOutcome
{
    Unknown,
    Pending,
    Paid,
    Closed,
    OrderNotFound,
}

public record ChannelQueryResult(ChannelQueryOutcome Outcome, CollectionPaymentObservation? Payment = null);

public record CollectionPaymentObservation(
    CollectionChannel Channel,
    string MerchantAccountId,
    string CollectionNo,
    string TradeNo,
    decimal Amount,
    CollectionCurrency Currency);

public enum ChannelCloseOutcome
{
    Closed = 0,

    /// <summary>关单接口确证订单不存在且不可付款。暂时查不到应返回 Unknown。</summary>
    OrderNotFound = 1,

    AlreadyPaid = 2,

    Unknown = 3,
}

public record ChannelCloseResult(ChannelCloseOutcome Outcome, CollectionPaymentObservation? Payment = null);
