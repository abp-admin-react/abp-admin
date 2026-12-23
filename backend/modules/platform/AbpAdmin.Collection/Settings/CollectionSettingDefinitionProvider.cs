using AbpAdmin.Collection.Localization;
using AbpAdmin.Settings;
using EasyAbp.Abp.SettingUi;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace AbpAdmin.Collection.Settings;

/// <summary>宿主保存需要全局提供者，未配置时读取需要默认值提供者。遗漏其一可能导致设置保存后读不到或默认值失效。</summary>
public class CollectionSettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        context.Add(
            Setting(CollectionSettings.MaxAmount.WechatNativeCny, "", "Collection.MaxAmount.WechatNativeCny")
                .WithUi(CollectionSettings.SettingUiGroups.WechatPay, group2: null, SettingUiConst.Components.Text),
            Setting(CollectionSettings.MaxAmount.AlipayPrecreateCny, "", "Collection.MaxAmount.AlipayPrecreateCny")
                .WithUi(CollectionSettings.SettingUiGroups.Alipay, group2: null, SettingUiConst.Components.Text),
            Setting(CollectionSettings.MaxAmount.StripeCheckoutUsd, "", "Collection.MaxAmount.StripeCheckoutUsd")
                .WithUi(CollectionSettings.SettingUiGroups.Stripe, group2: null, SettingUiConst.Components.Text),
            Setting(CollectionSettings.Balance.DebitCommandTimeoutSeconds, "15")
                .WithUi(CollectionSettings.SettingUiGroup, group2: null, SettingUiConst.Components.Text),

            Web3Setting(CollectionSettings.Withdraw.MinAmount, WithdrawDefaults.MinAmount),
            Web3Setting(CollectionSettings.Withdraw.FeeRate, WithdrawDefaults.FeeRate),
            Web3Setting(CollectionSettings.Withdraw.MaxDailyAmount, WithdrawDefaults.MaxDailyAmount),
            Web3Setting(CollectionSettings.Withdraw.MaxDailyCount, WithdrawDefaults.MaxDailyCount),
            Web3Setting(CollectionSettings.Withdraw.AutoApproveMaxAmount, WithdrawDefaults.AutoApproveMaxAmount),
            DomainSwitch(CollectionSettings.Withdraw.Halt),
            DomainSwitch(CollectionSettings.Withdraw.AutoHaltOnAnomaly),
            Web3Setting(CollectionSettings.Withdraw.BroadcastTimeoutMinutes, WithdrawDefaults.BroadcastTimeoutMinutes),
            Web3Setting(CollectionSettings.Withdraw.MaxRetries, WithdrawDefaults.MaxRetries),
            Web3Setting(CollectionSettings.Withdraw.HotWalletUsdtFloor, WithdrawDefaults.HotWalletUsdtFloor),
            Web3Setting(CollectionSettings.Withdraw.MinHotWalletBnb, WithdrawDefaults.MinHotWalletBnb),

            Web3Setting(CollectionSettings.Withdraw.BroadcastIntervalSeconds, WithdrawDefaults.BroadcastIntervalSeconds),
            Web3Setting(CollectionSettings.Withdraw.BroadcastBatchSize, WithdrawDefaults.BroadcastBatchSize),
            Web3Setting(CollectionSettings.Withdraw.AutoApproveBatchSize, WithdrawDefaults.AutoApproveBatchSize),
            DomainSwitch(CollectionSettings.Withdraw.Enabled),
            DomainSwitch(CollectionSettings.Chain.ScanEnabled),
            DomainSwitch(CollectionSettings.Chain.SweepEnabled),
            DomainSwitch(CollectionSettings.Chain.HotWalletWatchEnabled),
            DomainSwitch(CollectionSettings.WalletLedger.Enforce),
            Web3Setting(CollectionSettings.Chain.ScanIntervalSeconds, ChainDefaults.ScanIntervalSeconds),
            Web3Setting(CollectionSettings.Chain.SweepIntervalSeconds, ChainDefaults.SweepIntervalSeconds),
            Web3Setting(CollectionSettings.Chain.HotWalletWatchIntervalSeconds, ChainDefaults.HotWalletWatchIntervalSeconds),
            Web3Setting(CollectionSettings.Chain.Confirmations, ChainDefaults.Confirmations),
            Web3Setting(CollectionSettings.Chain.BlockRange, ChainDefaults.BlockRange),
            Web3Setting(CollectionSettings.Chain.ScanBehindBlocks, ChainDefaults.ScanBehindBlocks),
            Web3Setting(CollectionSettings.Chain.SweepRoundLimit, ""),
            Web3Setting(CollectionSettings.Chain.SweepTaskBatchSize, ChainDefaults.SweepTaskBatchSize),
            Web3Setting(CollectionSettings.Chain.FuelBnbLimit, ChainDefaults.FuelBnbLimit),
            Web3Setting(CollectionSettings.Chain.GasBnbAlertThreshold, ChainDefaults.GasBnbAlertThreshold),
            Web3Setting(CollectionSettings.Chain.RetryCooldownMinutes, ChainDefaults.RetryCooldownMinutes),
            Web3Setting(CollectionSettings.Chain.RebroadcastGraceMinutes, ChainDefaults.RebroadcastGraceMinutes),
            Web3Setting(CollectionSettings.Chain.SweepStuckMinutes, ChainDefaults.SweepStuckMinutes),
            Web3Setting(CollectionSettings.Chain.SkipRatioWindowMinutes, ChainDefaults.SkipRatioWindowMinutes),
            Web3Setting(CollectionSettings.Chain.SkipRatioThreshold, ChainDefaults.SkipRatioThreshold),
            new SettingDefinition(CollectionSettings.Chain.Runtime, defaultValue: "")
                .WithProviders(GlobalSettingValueProvider.ProviderName, DefaultValueSettingValueProvider.ProviderName),
            new SettingDefinition(CollectionSettings.Chain.MasterKey, isEncrypted: true)
                .WithProviders(GlobalSettingValueProvider.ProviderName, DefaultValueSettingValueProvider.ProviderName));
    }

    private static SettingDefinition Setting(string key, string defaultValue, string? resourceKey = null)
    {
        resourceKey ??= key;
        return new SettingDefinition(
                key,
                defaultValue,
                L("DisplayName:" + resourceKey),
                L("Description:" + resourceKey))
            .WithProviders(
                GlobalSettingValueProvider.ProviderName,
                DefaultValueSettingValueProvider.ProviderName);
    }

    private static SettingDefinition Web3Setting<T>(string key, T defaultValue) where T : struct, System.IFormattable
        => Web3Setting(key, defaultValue.ToString(null, System.Globalization.CultureInfo.InvariantCulture));

    private static SettingDefinition Web3Setting(string key, string defaultValue)
    {
        return Setting(key, defaultValue)
            .WithUi(CollectionSettings.SettingUiGroups.Web3,
                key.StartsWith(CollectionSettings.Prefix + ".Withdraw.", System.StringComparison.Ordinal)
                    ? "Withdraw"
                    : "Chain",
                SettingUiConst.Components.Text);
    }

    private static SettingDefinition DomainSwitch(string key) => Setting(key, "false");

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<CollectionResource>(name);
    }
}
