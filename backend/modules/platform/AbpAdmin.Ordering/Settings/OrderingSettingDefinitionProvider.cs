using AbpAdmin.Ordering.Localization;
using AbpAdmin.Settings;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace AbpAdmin.Ordering.Settings;

/// <summary>订单模块不能直接引用 EasyAbp。控件名须与 SettingUi 约定的小写字符串一致，否则设置页无法识别控件。</summary>
public class OrderingSettingDefinitionProvider : SettingDefinitionProvider
{
    private const string ComponentText = "text";
    private const string ComponentNumber = "number";

    public override void Define(ISettingDefinitionContext context)
    {
        context.Add(
            Setting(OrderingSettings.Quote.UsdCnyRate, OrderingSettings.Defaults.UsdCnyRate),
            Setting(OrderingSettings.Quote.ValidityMinutes, OrderingSettings.Defaults.ValidityMinutes.ToString(), ComponentNumber),
            Setting(OrderingSettings.Quote.WechatPercentRate, OrderingSettings.Defaults.DefaultPercentRate),
            Setting(OrderingSettings.Quote.WechatFixedFee, OrderingSettings.Defaults.DefaultFixedFee),
            Setting(OrderingSettings.Quote.WechatSettlementFloor, OrderingSettings.Defaults.DefaultSettlementFloor),
            Setting(OrderingSettings.Quote.WechatFixedFeeRate, OrderingSettings.Defaults.DefaultFixedFeeRate),
            Setting(OrderingSettings.Quote.AlipayPercentRate, OrderingSettings.Defaults.DefaultPercentRate),
            Setting(OrderingSettings.Quote.AlipayFixedFee, OrderingSettings.Defaults.DefaultFixedFee),
            Setting(OrderingSettings.Quote.AlipaySettlementFloor, OrderingSettings.Defaults.DefaultSettlementFloor),
            Setting(OrderingSettings.Quote.AlipayFixedFeeRate, OrderingSettings.Defaults.DefaultFixedFeeRate),
            Setting(OrderingSettings.Quote.StripePercentRate, OrderingSettings.Defaults.StripePercentRate),
            Setting(OrderingSettings.Quote.StripeFixedFee, OrderingSettings.Defaults.StripeFixedFee),
            Setting(OrderingSettings.Quote.StripeSettlementFloor, OrderingSettings.Defaults.DefaultSettlementFloor),
            Setting(OrderingSettings.Quote.StripeFixedFeeRate, OrderingSettings.Defaults.DefaultFixedFeeRate),
            Setting(OrderingSettings.Quote.BalanceUsdtPercentRate, OrderingSettings.Defaults.DefaultPercentRate),
            Setting(OrderingSettings.Quote.BalanceUsdtFixedFee, OrderingSettings.Defaults.DefaultFixedFee),
            Setting(OrderingSettings.Quote.BalanceUsdtSettlementFloor, OrderingSettings.Defaults.DefaultSettlementFloor),
            Setting(OrderingSettings.Quote.BalanceUsdtFixedFeeRate, OrderingSettings.Defaults.DefaultFixedFeeRate),
            Setting(OrderingSettings.Quote.BalanceUsdcPercentRate, OrderingSettings.Defaults.DefaultPercentRate),
            Setting(OrderingSettings.Quote.BalanceUsdcFixedFee, OrderingSettings.Defaults.DefaultFixedFee),
            Setting(OrderingSettings.Quote.BalanceUsdcSettlementFloor, OrderingSettings.Defaults.DefaultSettlementFloor),
            Setting(OrderingSettings.Quote.BalanceUsdcFixedFeeRate, OrderingSettings.Defaults.DefaultFixedFeeRate),
            Setting(OrderingSettings.Order.ExpiryHours, OrderingSettings.Defaults.ExpiryHours.ToString(), ComponentNumber));
    }

    private static SettingDefinition Setting(string name, string defaultValue, string component = ComponentText)
    {
        return new SettingDefinition(
            name,
            defaultValue,
            L("DisplayName:" + name),
            L("Description:" + name))
            .WithProviders(
                GlobalSettingValueProvider.ProviderName,
                DefaultValueSettingValueProvider.ProviderName)
            .WithUi(OrderingSettings.SettingUiGroup, group2: null, component);
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<OrderingResource>(name);
    }
}
