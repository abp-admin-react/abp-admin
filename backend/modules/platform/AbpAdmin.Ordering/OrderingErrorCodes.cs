namespace AbpAdmin.Ordering;

public static class OrderingErrorCodes
{
    public const string Namespace = "AbpAdmin.Ordering";

    public const string OrderNotFound = Namespace + ":OrderNotFound";

    public const string InvalidOrderStatus = Namespace + ":InvalidOrderStatus";

    public const string NotAFulfillableOrder = Namespace + ":NotAFulfillableOrder";

    public const string PayMethodUnavailable = Namespace + ":PayMethodUnavailable";

    public const string BelowMinimumAmount = Namespace + ":BelowMinimumAmount";

    public const string InvalidQuoteConfig = Namespace + ":InvalidQuoteConfig";

    public const string InvalidOrderInput = Namespace + ":InvalidOrderInput";

    public const string HostOnly = Namespace + ":HostOnly";
}
