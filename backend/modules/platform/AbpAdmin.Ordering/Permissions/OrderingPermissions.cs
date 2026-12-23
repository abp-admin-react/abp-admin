namespace AbpAdmin.Ordering.Permissions;

public static class OrderingPermissions
{
    public const string GroupName = "AbpAdmin.Ordering";

    public static class Orders
    {
        public const string Default = GroupName + ".Orders";

        public const string ViewAll = GroupName + ".Orders.ViewAll";

        public const string Fulfill = GroupName + ".Orders.Fulfill";

        public const string RecordManualRefund = GroupName + ".Orders.RecordManualRefund";
    }
}
