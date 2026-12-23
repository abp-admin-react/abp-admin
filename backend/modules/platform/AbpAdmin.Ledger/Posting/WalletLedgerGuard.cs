using AbpAdmin.Ledger.Integration.Contracts;
using Volo.Abp;

namespace AbpAdmin.Ledger.Posting;

public static class WalletLedgerGuard
{
    public static bool IsControlledBizType(string bizType)
    {
        return bizType is FinanceBizTypes.Deposit
            or FinanceBizTypes.Withdraw
            or FinanceBizTypes.Wallet
            or FinanceBizTypes.WalletAdjustment
            or FinanceBizTypes.OrderWallet;
    }

    public static bool TouchesControlled(string accountCode, string? bucket)
    {
        return accountCode is FinanceAccountCodes.UserAvailable or FinanceAccountCodes.UserFrozen
            || (accountCode == FinanceAccountCodes.Unearned
                && string.Equals(bucket, FinanceAccountCodes.OrderPrepayBucket, System.StringComparison.Ordinal));
    }

    public static void RejectManualAccount(string accountCode, string? bucket = null)
    {
        if (!TouchesControlled(accountCode, bucket))
        {
            return;
        }

        throw new BusinessException(FinanceErrorCodes.ControlledWalletAccount)
            .WithData("AccountCode", accountCode)
            .WithData("Bucket", bucket ?? "");
    }
}
