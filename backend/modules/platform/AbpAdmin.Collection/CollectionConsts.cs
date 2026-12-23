namespace AbpAdmin.Collection;

public static class CollectionConsts
{
    public const string DbTablePrefix = "Col";

    public const string ConnectionStringName = "Default";

    public const string SchemaHistoryTable = "__AbpAdminCollection_EFMigrationsHistory";

    public const int MaxCollectionNoLength = 64;

    public const int MaxBusinessTypeLength = 64;

    public const int MaxTradeNoLength = 128;

    public const int MaxPayloadLength = 2048;

    public const int MaxNoteLength = 512;

    public const string BscNetworkName = Contracts.CollectionNetworkConsts.BscNetworkName;

    public const long BscMainnetChainId = 56;

    public const int DefaultEstimatedArrivalMinutes = 60;

    public const int MaxEstimatedArrivalMinutes = 1440;

    public const string ScannerLockKey = "Collection:Scanner";

    public const string SweepLockKey = "Collection:Sweep";

    public const string WithdrawBroadcastLockKey = "Collection:WithdrawBroadcast";

    public const string HotWalletWatchLockKey = "Collection:HotWalletWatch";

    public const string MnemonicLockKey = "Collection:Mnemonic";

    /// <summary>日志采集靠固定前缀识别 Gas 余额不足、归集阻塞和代币暂停。改名前缀时须同步采集规则，否则会漏报。</summary>
    public const string AlertPrefixGasLow = "[Alert:GasLow] ";

    public const string AlertPrefixSweepStuck = "[Alert:SweepStuck] ";

    public const string AlertPrefixTokenPaused = "[Alert:TokenPaused] ";

    public const string AlertPrefixWithdrawHotWallet = "[Alert:WithdrawHotWallet] ";

    public const string AlertPrefixLockBackend = "[Alert:LockBackend] ";
}
