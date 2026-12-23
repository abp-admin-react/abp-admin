using System.Collections.Generic;
using AbpAdmin.Ledger.Integration.Contracts;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Collection.Ledger;

public class CollectionLedgerSeedProvider : ILedgerSeedProvider, ITransientDependency
{
    public IEnumerable<LedgerAccountSeed> Accounts { get; } = new LedgerAccountSeed[]
    {
        new(FinanceAccountCodes.OnChainAsset, "链上资产", FinAccountType.Asset, FinNormalSide.Debit),
        new(FinanceAccountCodes.UserAvailable, "用户可用余额", FinAccountType.Liability, FinNormalSide.Credit),
        new(FinanceAccountCodes.UserFrozen, "用户冻结余额", FinAccountType.Liability, FinNormalSide.Credit),
        new(FinanceAccountCodes.WithdrawFeeIncome, "提现手续费收入", FinAccountType.Income, FinNormalSide.Credit),
    };

    public IEnumerable<LedgerRuleSeed> Rules { get; } = new LedgerRuleSeed[]
    {
        new(FinanceBizTypes.WalletAdjustment, "increase", "用户余额调增",
            "[{\"debit\":\"3101\",\"credit\":\"2201\",\"note\":\"用户余额调增\"}]"),
        new(FinanceBizTypes.WalletAdjustment, "decrease", "用户余额调减",
            "[{\"debit\":\"2201\",\"credit\":\"3101\",\"note\":\"用户余额调减\"}]"),
        new(FinanceBizTypes.Deposit, FinanceBizTypes.Phases.Pay, "充值入账",
            "[{\"debit\":\"1001\",\"credit\":\"2201\",\"note\":\"充值入账\"}]"),
        new(FinanceBizTypes.Deposit, FinanceBizTypes.Phases.Fee, "充值手续费",
            "[{\"debit\":\"2201\",\"credit\":\"6003\",\"note\":\"充值手续费\"}]"),

        new(FinanceBizTypes.Withdraw, FinanceBizTypes.Phases.Freeze, "提现冻结：可用→冻结",
            "[{\"debit\":\"2201\",\"credit\":\"2202\",\"note\":\"提现冻结\"}]"),
        new(FinanceBizTypes.Withdraw, FinanceBizTypes.Phases.Unfreeze, "提现解冻：冻结→可用",
            "[{\"debit\":\"2202\",\"credit\":\"2201\",\"note\":\"提现解冻\"}]"),
        new(FinanceBizTypes.Withdraw, FinanceBizTypes.Phases.Approve, "提现审核：冻结→应付",
            "[{\"debit\":\"2202\",\"credit\":\"2241\",\"note\":\"提现审核通过\"}]"),
        new(FinanceBizTypes.Withdraw, FinanceBizTypes.Phases.FeeTake, "提现手续费：冻结→收入",
            "[{\"debit\":\"2202\",\"credit\":\"6003\",\"note\":\"提现手续费\"}]"),
        new(FinanceBizTypes.Withdraw, FinanceBizTypes.Phases.Payout, "提现打款：应付→链上资产",
            "[{\"debit\":\"2241\",\"credit\":\"1001\",\"note\":\"提现打款完成\"}]"),
        new(FinanceBizTypes.Withdraw, FinanceBizTypes.Phases.Refund, "提现失败退款：应付→可用",
            "[{\"debit\":\"2241\",\"credit\":\"2201\",\"note\":\"提现退款\"}]"),
        new(FinanceBizTypes.Withdraw, FinanceBizTypes.Phases.FeeRefund, "提现退手续费：收入→可用",
            "[{\"debit\":\"6003\",\"credit\":\"2201\",\"note\":\"提现退手续费\"}]"),

        new(FinanceBizTypes.Wallet, FinanceBizTypes.Phases.Post, "存量余额开账",
            "[{\"debit\":\"1001\",\"credit\":\"2201\",\"note\":\"存量余额开账\"}]"),

        new(FinanceBizTypes.OrderWallet, FinanceBizTypes.Phases.OrderDebit, "订单余额扣款",
            "[{\"debit\":\"2201\",\"credit\":\"2205\",\"note\":\"订单余额扣款\"}]"),
        new(FinanceBizTypes.OrderWallet, FinanceBizTypes.Phases.OrderRefund, "订单退回钱包",
            "[{\"debit\":\"2205\",\"credit\":\"2201\",\"note\":\"订单退回钱包\"}]"),
    };
}
