namespace AbpAdmin.Collection.Settings;

/// <summary>订单报价校验最低金额，收款创建按渠道和币种检查上限。只有空值表示不限，解析失败时放行会绕过限额。</summary>
public static class CollectionSettings
{
    public const string Prefix = "Collection";

    public const string SettingUiGroup = Prefix;

    public static class SettingUiGroups
    {
        public const string WechatPay = "WechatPay";
        public const string Alipay = "Alipay";
        public const string Stripe = "Stripe";
        public const string Web3 = "Web3";
    }

    public static class MaxAmount
    {
        public const string WechatNativeCny = Prefix + ".MaxAmount.WechatNative.Cny";
        public const string AlipayPrecreateCny = Prefix + ".MaxAmount.AlipayPrecreate.Cny";
        public const string StripeCheckoutUsd = Prefix + ".MaxAmount.StripeCheckout.Usd";
    }

    public static class Chain
    {
        public const string Runtime = Prefix + ".Chain.Runtime";

        public const string MasterKey = Prefix + ".Chain.MasterKey";

        public const string ScanEnabled = Prefix + ".Chain.ScanEnabled";

        public const string SweepEnabled = Prefix + ".Chain.SweepEnabled";

        public const string HotWalletWatchEnabled = Prefix + ".Chain.HotWalletWatchEnabled";

        public const string ScanIntervalSeconds = Prefix + ".Chain.ScanIntervalSeconds";

        public const string SweepIntervalSeconds = Prefix + ".Chain.SweepIntervalSeconds";

        public const string HotWalletWatchIntervalSeconds = Prefix + ".Chain.HotWalletWatchIntervalSeconds";

        public const string Confirmations = Prefix + ".Chain.Confirmations";

        public const string BlockRange = Prefix + ".Chain.BlockRange";

        public const string ScanBehindBlocks = Prefix + ".Chain.ScanBehindBlocks";

        public const string SweepRoundLimit = Prefix + ".Chain.SweepRoundLimit";

        public const string SweepTaskBatchSize = Prefix + ".Chain.SweepTaskBatchSize";

        public const string FuelBnbLimit = Prefix + ".Chain.FuelBnbLimit";

        public const string GasBnbAlertThreshold = Prefix + ".Chain.GasBnbAlertThreshold";

        public const string RetryCooldownMinutes = Prefix + ".Chain.RetryCooldownMinutes";

        public const string RebroadcastGraceMinutes = Prefix + ".Chain.RebroadcastGraceMinutes";

        public const string SweepStuckMinutes = Prefix + ".Chain.SweepStuckMinutes";

        public const string SkipRatioWindowMinutes = Prefix + ".Chain.SkipRatioWindowMinutes";

        public const string SkipRatioThreshold = Prefix + ".Chain.SkipRatioThreshold";
    }

    public static class Host
    {
        public const string MasterKey = Prefix + ":MasterKey";

        public const string EtherscanV2Endpoint = Prefix + ":Chain:EtherscanV2Endpoint";

        public const string AlertRecipientUserIds = Prefix + ":Chain:AlertRecipientUserIds";

        public const string ChainRoundBudgetSeconds = Prefix + ":Chain:RoundBudgetSeconds";

        public const string WithdrawRoundBudgetSeconds = Prefix + ":Withdraw:RoundBudgetSeconds";

        public static class Bootstrap
        {
            public const string ScanEnabled = Prefix + ":Bootstrap:ScanEnabled";
            public const string SweepEnabled = Prefix + ":Bootstrap:SweepEnabled";
            public const string WithdrawEnabled = Prefix + ":Bootstrap:WithdrawEnabled";
            public const string HotWalletWatchEnabled = Prefix + ":Bootstrap:HotWalletWatchEnabled";
        }
    }

    public static class Balance
    {
        public const string DebitCommandTimeoutSeconds = Prefix + ".Balance.DebitCommandTimeoutSeconds";
    }

    public static class Withdraw
    {
        public const string Enabled = Prefix + ".Withdraw.Enabled";

        public const string MinAmount = Prefix + ".Withdraw.MinAmount";

        public const string FeeRate = Prefix + ".Withdraw.FeeRate";

        public const string MaxDailyAmount = Prefix + ".Withdraw.MaxDailyAmount";

        public const string MaxDailyCount = Prefix + ".Withdraw.MaxDailyCount";

        public const string AutoApproveMaxAmount = Prefix + ".Withdraw.AutoApproveMaxAmount";

        public const string Halt = Prefix + ".Withdraw.Halt";

        public const string AutoHaltOnAnomaly = Prefix + ".Withdraw.AutoHaltOnAnomaly";

        public const string BroadcastTimeoutMinutes = Prefix + ".Withdraw.BroadcastTimeoutMinutes";

        public const string MaxRetries = Prefix + ".Withdraw.MaxRetries";

        public const string HotWalletUsdtFloor = Prefix + ".Withdraw.HotWalletUsdtFloor";

        public const string MinHotWalletBnb = Prefix + ".Withdraw.MinHotWalletBnb";

        public const string BroadcastIntervalSeconds = Prefix + ".Withdraw.BroadcastIntervalSeconds";

        public const string BroadcastBatchSize = Prefix + ".Withdraw.BroadcastBatchSize";

        public const string AutoApproveBatchSize = Prefix + ".Withdraw.AutoApproveBatchSize";
    }

    public static class WalletLedger
    {
        public const string Enforce = Prefix + ".WalletLedger.Enforce";
    }

}

public static class WithdrawDefaults
{
    public const decimal MinAmount = 10m;
    public const decimal FeeRate = 0.004m;
    public const decimal MaxDailyAmount = 50000m;
    public const int MaxDailyCount = 3;
    public const decimal AutoApproveMaxAmount = 100m;
    public const int BroadcastTimeoutMinutes = 30;
    public const int MaxRetries = 3;
    public const decimal HotWalletUsdtFloor = 1000m;
    public const decimal MinHotWalletBnb = 0.005m;
    public const int BroadcastIntervalSeconds = 15;
    public const int BroadcastBatchSize = 5;
    public const int AutoApproveBatchSize = 20;
}

public static class ChainDefaults
{
    public const int ScanIntervalSeconds = 20;
    public const int MaxScanIntervalSeconds = 4_294_967;
    public const int SweepIntervalSeconds = 60;
    public const int SweepTaskBatchSize = 20;
    public const int MaxSweepTaskBatchSize = 100;
    public const int HotWalletWatchIntervalSeconds = 300;
    public const int Confirmations = 15;
    public const int BlockRange = 50;
    public const int ScanBehindBlocks = 2000;
    public const decimal FuelBnbLimit = 0.005m;
    public const decimal GasBnbAlertThreshold = 0.02m;
    public const int RetryCooldownMinutes = 10;
    public const int RebroadcastGraceMinutes = 30;
    public const int SweepStuckMinutes = 120;
    public const int SkipRatioWindowMinutes = 1440;
    public const decimal SkipRatioThreshold = 0.9m;

    public const int MinIntervalSeconds = 5;
}
