namespace AbpAdmin.Ledger.Integration.Contracts;

public enum FinAccountType
{
    Asset = 0,
    Liability = 1,
    Equity = 2,
    Income = 3,
    Expense = 4
}

public enum FinNormalSide
{
    Debit = 0,
    Credit = 1
}

public enum FinOwnerType
{
    Platform = 0,
    User = 1,
    Agent = 2,
    Channel = 3
}

public enum FinVoucherStatus
{
    Posted = 0,
    Reversed = 1
}

/// <summary>状态值已按数字存入数据库。调整枚举顺序或复用编号会改变历史调账单的状态。</summary>
public enum FinManualAdjustStatus
{
    Draft = 0,
    Pending = 1,
    Rejected = 2,
    Posted = 3,
    Reversed = 4
}

public enum FinPeriodStatus
{
    Open = 0,
    Closed = 1
}

public enum FinPostingRuleStatus
{
    Draft = 0,
    Approved = 1,
    Deprecated = 2
}
