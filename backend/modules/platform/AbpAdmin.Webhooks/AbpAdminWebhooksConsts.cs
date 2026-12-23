namespace AbpAdmin.Webhooks;

public static class AbpAdminWebhooksConsts
{
    public const string DbTablePrefix = "Wh";

    public const string ConnectionStringName = "Default";

    public const string SchemaHistoryTable = "__AbpAdminWebhooks_EFMigrationsHistory";

    public const int DeliveryTimeoutSeconds = 10;

    public const int MaxResponseBodyLength = 2000;

    public const string AllowIntranetTargetsConfigurationKey = "Webhooks:AllowIntranetTargets";
}
