namespace AbpAdmin.Ledger.Integration.Contracts;

/// <summary>前端按错误码匹配文案，Ledger 模块按错误码确定 HTTP 状态。只改其中一处会使错误提示与响应状态不一致。</summary>
public static class FinanceErrorCodes
{
    public const string Namespace = "Finance";

    public const string AdjustSelfApproveNotAllowed = Namespace + ":Adjust:SelfApproveNotAllowed";

    public const string AdjustCreateDenied = Namespace + ":Adjust:CreateDenied";

    public const string AdjustSubmitDenied = Namespace + ":Adjust:SubmitDenied";

    public const string AdjustApproveDenied = Namespace + ":Adjust:ApproveDenied";

    public const string AdjustRejectDenied = Namespace + ":Adjust:RejectDenied";

    public const string AdjustReverseDenied = Namespace + ":Adjust:ReverseDenied";

    public const string AdjustInvalidStatus = Namespace + ":Adjust:InvalidStatus";

    public const string AdjustRejectReasonRequired = Namespace + ":Adjust:RejectReasonRequired";

    public const string AdjustNotApplicant = Namespace + ":Adjust:NotApplicant";

    public const string AdjustReopenDenied = Namespace + ":Adjust:ReopenDenied";

    public const string AdjustNotFound = Namespace + ":Adjust:NotFound";

    public const string AdjustInvalidInput = Namespace + ":Adjust:InvalidInput";

    public const string ReconcileInvalidRange = Namespace + ":Reconcile:InvalidRange";

    public const string IdempotencyConflict = Namespace + ":IdempotencyConflict";

    public const string UnbalancedVoucher = Namespace + ":UnbalancedVoucher";

    public const string LedgerDisabled = Namespace + ":LedgerDisabled";

    public const string PostingRuleNotFound = Namespace + ":PostingRuleNotFound";

    public const string InvalidEvent = Namespace + ":InvalidEvent";

    public const string AgentIdRequired = Namespace + ":AgentIdRequired";

    public const string AccountNotFound = Namespace + ":AccountNotFound";
    public const string AccountSystemReadOnly = Namespace + ":Account:SystemReadOnly";
    public const string AccountHasEntries = Namespace + ":Account:HasEntries";
    public const string AccountCodeDuplicate = Namespace + ":Account:CodeDuplicate";
    public const string AccountHasChildren = Namespace + ":Account:HasChildren";

    public const string InsufficientBalance = Namespace + ":InsufficientBalance";

    public const string VoucherNotFound = Namespace + ":VoucherNotFound";

    public const string VoucherNotReversible = Namespace + ":VoucherNotReversible";

    public const string ControlledWalletAccount = Namespace + ":ControlledWalletAccount";
}
