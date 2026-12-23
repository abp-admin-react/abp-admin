using System;

namespace AbpAdmin.RateLimiting;

public class OperationRateLimitingRuleContext
{
    public required OperationRateLimitingContext Context { get; set; }

    public required OperationRateLimitingRuleConfig RuleConfig { get; set; }

    public required string CacheKey { get; set; }
}

public class OperationRateLimitingRuleResult
{
    public bool IsAllowed { get; set; }

    public int RemainingCount { get; set; }

    public TimeSpan? RetryAfter { get; set; }

    public string? ErrorCode { get; set; }

    public string? WindowDescription { get; set; }
}
