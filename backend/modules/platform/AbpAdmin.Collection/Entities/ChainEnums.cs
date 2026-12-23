namespace AbpAdmin.Collection.Entities;

/// <summary>低于最低额和超精度均为终态。将跳过的进款重新推进到归集会错误增加余额。</summary>
public enum DepositOrderStatus
{
    PendingConfirm = 0,

    Confirmed = 1,

    SkippedBelowMinDeposit = 2,

    PrecisionOverflow = 3,

    Sweeping = 4,

    Swept = 5,
}

/// <summary>失败任务有自动重试和人工处理两类。统一重排队会让需要核实的任务再次广播。</summary>
public enum SweepTaskStatus
{
    Queued = 0,

    Fueling = 1,

    Sweeping = 2,

    Swept = 3,

    Failed = 4,
}

public enum WithdrawStatus
{
    Pending = 0,

    Processing = 1,

    Broadcasting = 2,

    Completed = 3,

    Rejected = 4,

    BroadcastFailed = 5,

    Cancelled = 6,
}
