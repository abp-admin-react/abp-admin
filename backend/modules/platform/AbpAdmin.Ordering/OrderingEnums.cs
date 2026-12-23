namespace AbpAdmin.Ordering;

public enum OrderType
{
    TopUp = 1,
    Business = 2,
}

/// <summary>已履约订单没有后续状态。允许回退会使已交付的订单再次进入支付流程。</summary>
public enum OrderStatus
{
    PendingPayment = 0,
    Paid = 1,
    Closed = 2,
    Fulfilled = 3,
}

public enum OrderCloseReason
{
    UserCancel = 1,
    Expired = 2,
}

/// <summary>
/// USDT 和 USDC 各有独立费率。若将两者合并为同一支付方式，报价唯一索引会让不同币种复用同一报价。
/// 切换支付方式前须取消旧收款，否则两个渠道都可能到账。付款后不得改变金额、币种和方式。
/// </summary>
public enum OrderingPayChannel
{
    WechatNative = 1,
    AlipayPrecreate = 2,
    StripeCheckout = 3,
    BalanceUsdt = 4,
    BalanceUsdc = 5,

    ChainDeposit = 6,
}

public static class OrderingPayChannelExtensions
{
    public static AbpAdmin.Collection.Contracts.CollectionChannel? ToCollectionChannel(this OrderingPayChannel channel)
    {
        return channel switch
        {
            OrderingPayChannel.WechatNative => AbpAdmin.Collection.Contracts.CollectionChannel.WechatNative,
            OrderingPayChannel.AlipayPrecreate => AbpAdmin.Collection.Contracts.CollectionChannel.AlipayPrecreate,
            OrderingPayChannel.StripeCheckout => AbpAdmin.Collection.Contracts.CollectionChannel.StripeCheckout,
            _ => null,
        };
    }

    public static bool IsBalance(this OrderingPayChannel channel)
    {
        return channel is OrderingPayChannel.BalanceUsdt or OrderingPayChannel.BalanceUsdc;
    }

    public static AbpAdmin.Collection.Contracts.CollectionCurrency? BalanceCurrency(this OrderingPayChannel channel)
    {
        return channel switch
        {
            OrderingPayChannel.BalanceUsdt => AbpAdmin.Collection.Contracts.CollectionCurrency.Usdt,
            OrderingPayChannel.BalanceUsdc => AbpAdmin.Collection.Contracts.CollectionCurrency.Usdc,
            _ => null,
        };
    }

    public static OrderingPayChannel FromCollectionChannel(AbpAdmin.Collection.Contracts.CollectionChannel channel)
    {
        return channel switch
        {
            AbpAdmin.Collection.Contracts.CollectionChannel.WechatNative => OrderingPayChannel.WechatNative,
            AbpAdmin.Collection.Contracts.CollectionChannel.AlipayPrecreate => OrderingPayChannel.AlipayPrecreate,
            AbpAdmin.Collection.Contracts.CollectionChannel.StripeCheckout => OrderingPayChannel.StripeCheckout,
            _ => throw new System.ArgumentOutOfRangeException(nameof(channel), channel, null),
        };
    }
}

public enum QuoteStatus
{
    Active = 1,
    Expired = 2,
}
