namespace AbpAdmin.Collection.Contracts;

/// <summary>订单模块按收款错误码映射提示。改动 AbpAdmin.Collection: 前缀会使客户端找不到对应文案。</summary>
public static class CollectionErrorCodes
{
    public const string Namespace = "AbpAdmin.Collection";

    public const string InvalidAmount = Namespace + ":InvalidAmount";

    public const string PendingCollectionConflict = Namespace + ":PendingCollectionConflict";

    public const string AmountExceedsChannelLimit = Namespace + ":AmountExceedsChannelLimit";

    public const string ChannelNotConfigured = Namespace + ":ChannelNotConfigured";

    public const string StripeExpiryTooShort = Namespace + ":StripeExpiryTooShort";

    public const string CollectionNotFound = Namespace + ":CollectionNotFound";

    public const string InsufficientBalance = Namespace + ":InsufficientBalance";

    public const string DebitConflict = Namespace + ":DebitConflict";

    public const string DepositNotOpen = Namespace + ":DepositNotOpen";

    public const string ChannelOutcomeUnknown = Namespace + ":ChannelOutcomeUnknown";

    public const string ChannelFailed = Namespace + ":ChannelFailed";

    public const string HostOnly = Namespace + ":HostOnly";

    public const string TryAgain = Namespace + ":TryAgain";

    public const string MnemonicResetRefused = Namespace + ":MnemonicResetRefused";
    public const string LegacyWalletInvalidManifest = Namespace + ":LegacyWalletInvalidManifest";
    public const string LegacyWalletMnemonicInvalid = Namespace + ":LegacyWalletMnemonicInvalid";
    public const string LegacyWalletAddressMismatch = Namespace + ":LegacyWalletAddressMismatch";
    public const string LegacyWalletUnknownUser = Namespace + ":LegacyWalletUnknownUser";
    public const string LegacyWalletWorkersRunning = Namespace + ":LegacyWalletWorkersRunning";
    public const string LegacyWalletTargetOccupied = Namespace + ":LegacyWalletTargetOccupied";

    public const string MasterKeyMissing = Namespace + ":MasterKeyMissing";

    public const string InvalidRpcUrl = Namespace + ":InvalidRpcUrl";

    public const string TransactionRpcRequired = Namespace + ":TransactionRpcRequired";

    public const string InvalidVaultAddress = Namespace + ":InvalidVaultAddress";

    public const string InvalidCap = Namespace + ":InvalidCap";

    public const string InvalidChainRuntimeSettings = Namespace + ":InvalidChainRuntimeSettings";
    public const string InvalidAnkrSettings = Namespace + ":InvalidAnkrSettings";
    public const string InvalidEstimatedArrivalMinutes = Namespace + ":InvalidEstimatedArrivalMinutes";

    public const string InvalidApiKey = Namespace + ":InvalidApiKey";

    public const string ApiKeyExists = Namespace + ":ApiKeyExists";

    public const string BalanceStateConflict = Namespace + ":BalanceStateConflict";

    public const string WithdrawActionConflict = Namespace + ":WithdrawActionConflict";

    public const string WithdrawDisabled = Namespace + ":WithdrawDisabled";

    public const string WithdrawHalted = Namespace + ":WithdrawHalted";

    public const string WithdrawNotFound = Namespace + ":WithdrawNotFound";

    public const string WithdrawNotOwner = Namespace + ":WithdrawNotOwner";

    public const string WithdrawInvalidAddress = Namespace + ":WithdrawInvalidAddress";

    public const string WithdrawBelowMin = Namespace + ":WithdrawBelowMin";

    public const string WithdrawDailyAmountExceeded = Namespace + ":WithdrawDailyAmountExceeded";

    public const string WithdrawDailyCountExceeded = Namespace + ":WithdrawDailyCountExceeded";

    public const string WithdrawInvalidStatus = Namespace + ":WithdrawInvalidStatus";

    public const string WithdrawRemarkRequired = Namespace + ":WithdrawRemarkRequired";

    public const string WithdrawRetryLimitReached = Namespace + ":WithdrawRetryLimitReached";

    public const string HotWalletNotConfigured = Namespace + ":HotWalletNotConfigured";

    public const string WithdrawNetworkUnsupported = Namespace + ":WithdrawNetworkUnsupported";

    public const string HotWalletInsolvent = Namespace + ":HotWalletInsolvent";

    public const string WithdrawBreakerOpen = Namespace + ":WithdrawBreakerOpen";

    public const string HotWalletGasShort = Namespace + ":HotWalletGasShort";

    public const string WithdrawPendingOutbound = Namespace + ":WithdrawPendingOutbound";

    public const string WithdrawBroadcastSenderUnknown = Namespace + ":WithdrawBroadcastSenderUnknown";

    public const string WithdrawReceiptMismatch = Namespace + ":WithdrawReceiptMismatch";

    public const string VaultHasLegacySweep = Namespace + ":VaultHasLegacySweep";

    public const string WithdrawRecentPayoutExists = Namespace + ":WithdrawRecentPayoutExists";

    public const string DepositNotReleasable = Namespace + ":DepositNotReleasable";

    public const string SweepTaskNotFound = Namespace + ":SweepTaskNotFound";

    public const string SweepTaskNotRetryable = Namespace + ":SweepTaskNotRetryable";

    public const string HotWalletTxnNotFound = Namespace + ":HotWalletTxnNotFound";

    public const string HotWalletTxnNotAckable = Namespace + ":HotWalletTxnNotAckable";

    public const string WalletLedgerPending = Namespace + ":WalletLedgerPending";

    public const string WalletLedgerNotEnforced = Namespace + ":WalletLedgerNotEnforced";

    public const string WalletRefundConflict = Namespace + ":WalletRefundConflict";

    public const string WalletRefundExceeds = Namespace + ":WalletRefundExceeds";

    public const string WalletRefundNotAllowed = Namespace + ":WalletRefundNotAllowed";
}
