using System;
using System.Threading.Tasks;

namespace AbpAdmin.RateLimiting;

public interface IOperationRateLimitingStore
{
    Task<OperationRateLimitingCounter> GetOrAddAsync(string cacheKey, TimeSpan windowDuration, TimeSpan cacheExpiration);

    Task<OperationRateLimitingCounter> IncrementAsync(string cacheKey, TimeSpan windowDuration, TimeSpan cacheExpiration);

    Task ResetAsync(string cacheKey);
}

public class OperationRateLimitingCounter
{
    public int Count { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }
}
