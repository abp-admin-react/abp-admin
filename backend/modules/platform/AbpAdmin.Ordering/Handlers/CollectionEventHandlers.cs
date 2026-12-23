using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Ordering.Orders;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Uow;

namespace AbpAdmin.Ordering.Handlers;

public class CollectionCompletedEventHandler
    : IDistributedEventHandler<CollectionCompletedEto>, ITransientDependency
{
    private readonly OrderPaymentManager _orderPaymentManager;

    public CollectionCompletedEventHandler(OrderPaymentManager orderPaymentManager)
    {
        _orderPaymentManager = orderPaymentManager;
    }

    [UnitOfWork]
    public virtual async Task HandleEventAsync(CollectionCompletedEto eto)
    {
        if (eto.BusinessType != OrderingConsts.OrderBusinessType)
        {
            return;
        }

        await _orderPaymentManager.HandleCollectionCompletedAsync(
            eto.BusinessId,
            eto.CollectionId,
            OrderingPayChannelExtensions.FromCollectionChannel(eto.Channel),
            CollectionAmounts.Parse(eto.Amount),
            eto.Currency,
            eto.ChannelTradeNo,
            eto.CompletedAt);
    }
}

public class CollectionRefundSucceededEventHandler(OrderPaymentManager orderPaymentManager)
    : IDistributedEventHandler<CollectionRefundSucceededEto>, ITransientDependency
{
    [UnitOfWork]
    public virtual Task HandleEventAsync(CollectionRefundSucceededEto eto) =>
        eto.BusinessType == OrderingConsts.OrderBusinessType
            ? orderPaymentManager.HandleCollectionRefundSucceededAsync(eto)
            : Task.CompletedTask;
}

public class BalanceCreditedEventHandler
    : IDistributedEventHandler<AbpAdmin.Collection.Contracts.BalanceCreditedEto>, ITransientDependency
{
    private readonly OrderPaymentManager _orderPaymentManager;

    public BalanceCreditedEventHandler(OrderPaymentManager orderPaymentManager)
    {
        _orderPaymentManager = orderPaymentManager;
    }

    [UnitOfWork]
    public virtual async Task HandleEventAsync(AbpAdmin.Collection.Contracts.BalanceCreditedEto eto)
    {
        await _orderPaymentManager.HandleBalanceCreditedAsync(
            eto.BalanceTxnId, eto.UserId, eto.Currency, eto.Amount, eto.CompletedAt);
    }
}

public class BalanceDebitedEventHandler
    : IDistributedEventHandler<AbpAdmin.Collection.Contracts.BalanceDebitedEto>, ITransientDependency
{
    private readonly OrderPaymentManager _orderPaymentManager;

    public BalanceDebitedEventHandler(OrderPaymentManager orderPaymentManager)
    {
        _orderPaymentManager = orderPaymentManager;
    }

    [UnitOfWork]
    public virtual async Task HandleEventAsync(AbpAdmin.Collection.Contracts.BalanceDebitedEto eto)
    {
        if (eto.BusinessType != OrderingConsts.OrderBusinessType)
        {
            return;
        }

        await _orderPaymentManager.HandleBalanceDebitedAsync(
            eto.BusinessId, eto.BalanceTxnId,
            AbpAdmin.Collection.Contracts.CollectionAmounts.Parse(eto.Amount), eto.Currency);
    }
}
