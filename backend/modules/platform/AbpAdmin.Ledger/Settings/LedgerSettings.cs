namespace AbpAdmin.Ledger.Settings;

public static class LedgerSettings
{
    public const string SettingUiGroup = "Finance";

    private const string Prefix = "Finance.Ledger";

    public const string Enabled = Prefix + ".Enabled";
    public const string WalletUseLedgerProjection = "Finance.Wallet.UseLedgerProjection";
}
