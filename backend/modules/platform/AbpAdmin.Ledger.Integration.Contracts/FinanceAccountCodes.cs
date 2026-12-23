namespace AbpAdmin.Ledger.Integration.Contracts;

public static class FinanceAccountCodes
{
    public const string ChannelClearing = "1002";
    public const string AccountsReceivable = "1122";
    public const string AccountsPayable = "2241";
    public const string Unearned = "2205";

    /// <summary>订单余额支付的预收桶。空桶 2205 仍是普通预收，不能拿来退订单。</summary>
    public const string OrderPrepayBucket = "order";
    public const string OpeningEquity = "3001";
    public const string ManualAdjust = "3101";
    public const string RetainedEarnings = "3104";
    public const string ServiceIncome = "6002";
    public const string MainCost = "6401";
    public const string GeneralExpense = "6602";

    public const string OnChainAsset = "1001";
    public const string UserAvailable = "2201";
    public const string UserFrozen = "2202";
    public const string AgentPayable = "2203";
    public const string RentIncome = "6001";
    public const string CommissionExpense = "6601";

    public const string WithdrawFeeIncome = "6003";
}
