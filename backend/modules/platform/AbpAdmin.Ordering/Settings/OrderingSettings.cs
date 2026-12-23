namespace AbpAdmin.Ordering.Settings;

/// <summary>费率调整只影响新报价。重算已生成的报价会使渠道应付金额和订单快照不符。</summary>
public static class OrderingSettings
{
    public const string Prefix = "Ordering";

    public const string SettingUiGroup = Prefix;

    public static class Quote
    {
        public const string UsdCnyRate = Prefix + ".Quote.UsdCnyRate";

        public const string ValidityMinutes = Prefix + ".Quote.ValidityMinutes";

        public const string WechatPercentRate = Prefix + ".Quote.Wechat.PercentRate";
        public const string WechatFixedFee = Prefix + ".Quote.Wechat.FixedFee";
        public const string WechatSettlementFloor = Prefix + ".Quote.Wechat.SettlementFloor";
        public const string WechatFixedFeeRate = Prefix + ".Quote.Wechat.FixedFeeRate";

        public const string AlipayPercentRate = Prefix + ".Quote.Alipay.PercentRate";
        public const string AlipayFixedFee = Prefix + ".Quote.Alipay.FixedFee";
        public const string AlipaySettlementFloor = Prefix + ".Quote.Alipay.SettlementFloor";
        public const string AlipayFixedFeeRate = Prefix + ".Quote.Alipay.FixedFeeRate";

        public const string StripePercentRate = Prefix + ".Quote.Stripe.PercentRate";
        public const string StripeFixedFee = Prefix + ".Quote.Stripe.FixedFee";
        public const string StripeSettlementFloor = Prefix + ".Quote.Stripe.SettlementFloor";
        public const string StripeFixedFeeRate = Prefix + ".Quote.Stripe.FixedFeeRate";

        public const string BalanceUsdtPercentRate = Prefix + ".Quote.BalanceUsdt.PercentRate";
        public const string BalanceUsdtFixedFee = Prefix + ".Quote.BalanceUsdt.FixedFee";
        public const string BalanceUsdtSettlementFloor = Prefix + ".Quote.BalanceUsdt.SettlementFloor";
        public const string BalanceUsdtFixedFeeRate = Prefix + ".Quote.BalanceUsdt.FixedFeeRate";

        public const string BalanceUsdcPercentRate = Prefix + ".Quote.BalanceUsdc.PercentRate";
        public const string BalanceUsdcFixedFee = Prefix + ".Quote.BalanceUsdc.FixedFee";
        public const string BalanceUsdcSettlementFloor = Prefix + ".Quote.BalanceUsdc.SettlementFloor";
        public const string BalanceUsdcFixedFeeRate = Prefix + ".Quote.BalanceUsdc.FixedFeeRate";
    }

    public static class Order
    {
        public const string ExpiryHours = Prefix + ".Order.ExpiryHours";
    }

    public static class Defaults
    {
        public const string UsdCnyRate = "7.2";

        public const decimal UsdCnyRateValue = 7.2m;

        public const int ValidityMinutes = 15;

        /// <summary>Stripe 报价的固定费默认至少为 0.30 美元。低于此值可能无法覆盖渠道手续费。</summary>
        public const string StripeFixedFee = "0.30";

        public const string StripePercentRate = "0.029";

        public const int ExpiryHours = 24;

        public const string DefaultPercentRate = "0.006";

        public const decimal DefaultPercentRateValue = 0.006m;

        public const string DefaultFixedFee = "0";
        public const string DefaultSettlementFloor = "0";
        public const string DefaultFixedFeeRate = "0";
    }
}
