using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Caching;
using Volo.Abp.DistributedLocking;

namespace AbpAdmin.RateLimiting;

public class DistributedCacheOperationRateLimitingStore : IOperationRateLimitingStore
{
    private readonly IDistributedCache<OperationRateLimitingCounterCacheItem> _cache;
    private readonly IAbpDistributedLock _distributedLock;
    private readonly AbpAdminOperationRateLimitingOptions _options;

    public DistributedCacheOperationRateLimitingStore(
        IDistributedCache<OperationRateLimitingCounterCacheItem> cache,
        IAbpDistributedLock distributedLock,
        IOptions<AbpAdminOperationRateLimitingOptions> options)
    {
        _cache = cache;
        _distributedLock = distributedLock;
        _options = options.Value;
    }

    public async Task<OperationRateLimitingCounter> GetOrAddAsync(
        string cacheKey,
        TimeSpan windowDuration,
        TimeSpan cacheExpiration)
    {
        var item = await _cache.GetAsync(cacheKey);
        if (item != null)
        {
            if (item.ExpiresAt.HasValue && item.ExpiresAt.Value <= DateTimeOffset.UtcNow)
            {
                await _cache.RemoveAsync(cacheKey);
            }
            else
            {
                return new OperationRateLimitingCounter
                {
                    Count = item.Count,
                    ExpiresAt = item.ExpiresAt
                };
            }
        }

        var expiresAt = DateTimeOffset.UtcNow.Add(windowDuration);
        var newItem = new OperationRateLimitingCounterCacheItem(0, expiresAt);
        await _cache.SetAsync(
            cacheKey,
            newItem,
            new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
            {
                AbsoluteExpiration = expiresAt
            });

        return new OperationRateLimitingCounter
        {
            Count = 0,
            ExpiresAt = expiresAt
        };
    }

    public async Task<OperationRateLimitingCounter> IncrementAsync(
        string cacheKey,
        TimeSpan windowDuration,
        TimeSpan cacheExpiration)
    {
        var lockKey = $"orl:lock:{cacheKey}";
        await using var handle = await _distributedLock.TryAcquireAsync(lockKey, _options.LockTimeout);
        if (handle == null)
        {
            throw new AbpException($"获取操作限流分布式锁超时：{lockKey}");
        }

        var item = await _cache.GetAsync(cacheKey);
        if (item == null ||
            (item.ExpiresAt.HasValue && item.ExpiresAt.Value <= DateTimeOffset.UtcNow))
        {
            item = new OperationRateLimitingCounterCacheItem(1, DateTimeOffset.UtcNow.Add(windowDuration));
        }
        else
        {
            item.Count++;
        }

        await _cache.SetAsync(
            cacheKey,
            item,
            new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
            {
                AbsoluteExpiration = item.ExpiresAt ?? DateTimeOffset.UtcNow.Add(cacheExpiration)
            });

        return new OperationRateLimitingCounter
        {
            Count = item.Count,
            ExpiresAt = item.ExpiresAt
        };
    }

    public async Task ResetAsync(string cacheKey)
    {
        await _cache.RemoveAsync(cacheKey);
    }
}
