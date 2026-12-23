using System;
using System.Threading.Tasks;

namespace AbpAdmin.RateLimiting;

public class FixedWindowRateLimitingRule : IOperationRateLimitingRule
{
    private readonly IOperationRateLimitingStore _store;
    private readonly IOperationRateLimitingFormatter _formatter;

    public FixedWindowRateLimitingRule(
        IOperationRateLimitingStore store,
        IOperationRateLimitingFormatter formatter)
    {
        _store = store;
        _formatter = formatter;
    }

    public async Task<OperationRateLimitingRuleResult> CheckAsync(OperationRateLimitingRuleContext context)
    {
        if (context.RuleConfig.MaxCount == 0)
        {
            return CreateDeniedResult(context, retryAfter: null);
        }

        var counter = await _store.GetOrAddAsync(
            context.CacheKey,
            context.RuleConfig.Duration,
            context.RuleConfig.Duration);

        if (counter.Count >= context.RuleConfig.MaxCount)
        {
            return CreateDeniedResult(context, GetRetryAfter(counter.ExpiresAt));
        }

        return new OperationRateLimitingRuleResult
        {
            IsAllowed = true,
            RemainingCount = context.RuleConfig.MaxCount - counter.Count
        };
    }

    public async Task IncrementAsync(OperationRateLimitingRuleContext context)
    {
        if (context.RuleConfig.MaxCount == 0)
        {
            return;
        }

        await _store.IncrementAsync(
            context.CacheKey,
            context.RuleConfig.Duration,
            context.RuleConfig.Duration);
    }

    public async Task<OperationRateLimitingStatus> GetStatusAsync(OperationRateLimitingRuleContext context)
    {
        if (context.RuleConfig.MaxCount == 0)
        {
            return new OperationRateLimitingStatus
            {
                IsAllowed = false,
                RemainingCount = 0,
                RetryAfter = null
            };
        }

        var counter = await _store.GetOrAddAsync(
            context.CacheKey,
            context.RuleConfig.Duration,
            context.RuleConfig.Duration);

        var isAllowed = counter.Count < context.RuleConfig.MaxCount;
        return new OperationRateLimitingStatus
        {
            IsAllowed = isAllowed,
            RemainingCount = Math.Max(0, context.RuleConfig.MaxCount - counter.Count),
            RetryAfter = isAllowed ? null : GetRetryAfter(counter.ExpiresAt)
        };
    }

    public Task ResetAsync(OperationRateLimitingRuleContext context)
    {
        return _store.ResetAsync(context.CacheKey);
    }

    private static TimeSpan? GetRetryAfter(DateTimeOffset? expiresAt)
    {
        var remaining = expiresAt - DateTimeOffset.UtcNow;
        return remaining > TimeSpan.Zero ? remaining : null;
    }

    private OperationRateLimitingRuleResult CreateDeniedResult(
        OperationRateLimitingRuleContext context,
        TimeSpan? retryAfter)
    {
        var isBan = context.RuleConfig.MaxCount == 0;
        return new OperationRateLimitingRuleResult
        {
            IsAllowed = false,
            ErrorCode = context.RuleConfig.ErrorCode
                ?? (isBan
                    ? AbpAdminDomainErrorCodes.RateLimiting.OperationBanned
                    : AbpAdminDomainErrorCodes.RateLimiting.OperationRateLimitExceeded),
            RemainingCount = 0,
            RetryAfter = retryAfter,
            WindowDescription = isBan
                ? null
                : _formatter.FormatWindowDescription(context.RuleConfig.Duration, context.RuleConfig.MaxCount)
        };
    }
}
