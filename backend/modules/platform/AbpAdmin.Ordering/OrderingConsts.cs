namespace AbpAdmin.Ordering;

public static class OrderingConsts
{
    public const string DbTablePrefix = "Ord";

    public const string ConnectionStringName = "Default";

    public const string SchemaHistoryTable = "__AbpAdminOrdering_EFMigrationsHistory";

    public const int MaxOrderNoLength = 64;

    public const int MaxSubjectLength = 256;

    public const int MaxNoteLength = 512;

    public const int MaxTradeNoLength = 128;

    /// <summary>收款按业务类型和单号识别原单。只改类型名称会让历史订单无法匹配收款。</summary>
    public const string OrderBusinessType = "Order";

    public const string BscNetworkName = AbpAdmin.Collection.Contracts.CollectionNetworkConsts.BscNetworkName;
}
