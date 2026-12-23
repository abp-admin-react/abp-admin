namespace AbpAdmin.Collection.Contracts;

public enum CollectionChannel
{
    WechatNative = 1,
    AlipayPrecreate = 2,
    StripeCheckout = 3,
}

public enum CollectionCurrency
{
    Cny = 1,
    Usd = 2,
    Usdt = 3,
    Usdc = 4,
}

public enum CollectionStatus
{
    Pending = 0,
    Completed = 1,
    Closed = 2,
    ChannelFailed = 3,
}

public static class CollectionBusinessTypes
{
    public const string TopUp = "TopUp";

    public const string Withdraw = "Withdraw";
}

public static class BalanceActions
{
    public const string DepositCredit = "DepositCredit";
    public const string BusinessDebit = "BusinessDebit";
    public const string DebitReverse = "DebitReverse";
    public const string ManualAdjust = "ManualAdjust";

    public const string WithdrawFreeze = "WithdrawFreeze";
    public const string WithdrawUnfreeze = "WithdrawUnfreeze";
    public const string WithdrawSettle = "WithdrawSettle";
    public const string WithdrawRefund = "WithdrawRefund";

    public const string WalletRefund = "WalletRefund";
}
