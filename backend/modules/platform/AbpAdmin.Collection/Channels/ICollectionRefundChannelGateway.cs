using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;

namespace AbpAdmin.Collection.Channels;

public interface ICollectionRefundChannelGateway
{
    CollectionChannel Channel { get; }
    string MerchantAccountId { get; }

    Task<CollectionRefundChannelResult> RefundAsync(
        CollectionRefundChannelRequest request, CancellationToken cancellationToken = default);

    Task<CollectionRefundChannelResult> QueryRefundAsync(
        CollectionRefundChannelRequest request, CancellationToken cancellationToken = default);
}

public record CollectionRefundChannelRequest(
    string MerchantRefundNo,
    string CollectionNo,
    string ChannelTradeNo,
    decimal PaidAmount,
    decimal RefundAmount,
    CollectionCurrency Currency);

public record CollectionRefundChannelResult(
    CollectionRefundOutcome Outcome,
    CollectionRefundConfirmationInput? Confirmation = null);
