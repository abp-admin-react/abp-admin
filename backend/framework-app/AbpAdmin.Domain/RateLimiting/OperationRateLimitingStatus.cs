using System;

namespace AbpAdmin.RateLimiting;

public class OperationRateLimitingStatus
{
    public bool IsAllowed { get; set; }

    public int RemainingCount { get; set; }

    public TimeSpan? RetryAfter { get; set; }

    public int MaxCount { get; set; }

    public int CurrentCount { get; set; }
}
