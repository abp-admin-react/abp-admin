namespace AbpAdmin.RateLimiting;

public static class OperationRateLimitingPartitionKeys
{
    public const int MaxLength = 256;

    public static string? Bound(string? value)
        => string.IsNullOrEmpty(value) || value.Length <= MaxLength ? value : value[..MaxLength];
}
