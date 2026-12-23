using System;

namespace AbpAdmin.RateLimiting;

public class OperationRateLimitingPolicyBuilder
{
    private readonly OperationRateLimitingPolicy _policy;

    public OperationRateLimitingPolicyBuilder(OperationRateLimitingPolicy policy)
    {
        _policy = policy;
    }

    public OperationRateLimitingPolicyBuilder WithFixedWindow(TimeSpan duration, int maxCount)
        => AddRule(r => r.WithFixedWindow(duration, maxCount));

    public OperationRateLimitingPolicyBuilder AddRule(Action<OperationRateLimitingRuleBuilder> builder)
    {
        var config = new OperationRateLimitingRuleConfig();
        builder(new OperationRateLimitingRuleBuilder(config));
        _policy.Rules.Add(config);
        return this;
    }

    public OperationRateLimitingPolicyBuilder AddRule<TRule>() where TRule : IOperationRateLimitingRule
    {
        _policy.Rules.Add(new OperationRateLimitingRuleConfig { RuleType = typeof(TRule) });
        return this;
    }

    public OperationRateLimitingPolicyBuilder ClearRules()
    {
        _policy.Rules.Clear();
        return this;
    }
}
