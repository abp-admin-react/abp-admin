using System;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.RateLimiting;

[Serializable]
[IgnoreMultiTenancy]
public class OperationRateLimitingCounterCacheItem
{
    public int Count { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }

    public OperationRateLimitingCounterCacheItem()
    {
    }

    public OperationRateLimitingCounterCacheItem(int count, DateTimeOffset? expiresAt)
    {
        Count = count;
        ExpiresAt = expiresAt;
    }
}
