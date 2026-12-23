using System.Collections.Generic;

namespace AbpAdmin.Ledger.Integration.Contracts;

/// <summary>规则只按业务类型和阶段查找。批次键用于区分凭证，加入规则匹配会让同一规则无法跨批次使用。</summary>
public static class FinanceBizTypes
{
    public const string DemoCredit = "demo.credit";
    public const string DemoRent = "demo.rent";
    public const string DemoCommission = "demo.commission";
    public const string Payment = "payment";
    public const string Wallet = "wallet";
    public const string ManualAdjust = "manual-adjust";
    public const string WalletAdjustment = "wallet-adjust";

    public const string Deposit = "deposit";

    public const string Withdraw = "withdraw";

    public const string OrderWallet = "order-wallet";

    public static class Phases
    {
        public const string Pay = "pay";
        public const string Recognize = "recognize";
        public const string Refund = "refund";
        public const string Accrue = "accrue";
        public const string Settle = "settle";
        public const string Freeze = "freeze";
        public const string Settled = "settled";
        public const string Post = "post";

        public const string Approve = "approve";

        public const string FeeTake = "fee-take";

        public const string Payout = "payout";

        public const string Unfreeze = "unfreeze";

        public const string FeeRefund = "fee-refund";

        public const string Fee = "fee";

        public const string OrderDebit = "order-debit";

        public const string OrderRefund = "order-refund";
    }

    public static readonly IReadOnlyList<string> IncomePhases = new[] { Phases.Pay, Phases.Settled };
    public static readonly IReadOnlyList<string> ExpensePhases = new[] { Phases.Refund, Phases.Payout };
}
