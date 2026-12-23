namespace AbpAdmin.Webhooks;

/// <summary>实体校验和数据库列宽共用长度上限。只放宽校验会让通过校验的输入在写库时失败。</summary>
public static class WebhooksConsts
{
    public const int MaxWebhookUriLength = 512;
    public const int MaxSecretLength = 256;
    public const int MaxDescriptionLength = 256;
    public const int MaxEventNameLength = 128;
    public const int MaxPayloadLength = 65536;
}
