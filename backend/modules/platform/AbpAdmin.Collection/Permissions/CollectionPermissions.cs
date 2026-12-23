namespace AbpAdmin.Collection.Permissions;

public static class CollectionPermissions
{
    public const string GroupName = "AbpAdmin.Collection";

    public static class Collections
    {
        public const string Default = GroupName + ".Collections";
    }

    public static class Payments
    {
        public const string View = GroupName + ".Payments.View";
        public const string Reconcile = GroupName + ".Payments.Reconcile";
        public const string Refund = GroupName + ".Payments.Refund";
    }

    public static class BalanceAdjustments
    {
        public const string View = GroupName + ".BalanceAdjustments.View";
        public const string Create = GroupName + ".BalanceAdjustments.Create";
        public const string Approve = GroupName + ".BalanceAdjustments.Approve";
        public const string Reject = GroupName + ".BalanceAdjustments.Reject";
        public const string ApproveOwn = GroupName + ".BalanceAdjustments.ApproveOwn";
    }

    public static class Network
    {
        public const string Admin = GroupName + ".Network.Admin";
    }

    public static class Withdraw
    {
        public const string Admin = GroupName + ".WithdrawAdmin";
    }

    public static class WalletRefunds
    {
        public const string Refund = GroupName + ".WalletRefunds.Refund";
    }
}
