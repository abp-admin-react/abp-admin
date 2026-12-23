using System;
using System.Collections.Generic;

namespace AbpAdmin.RateLimiting;

public class OperationRateLimitingPolicy
{
    public string Name { get; }

    public List<OperationRateLimitingRuleConfig> Rules { get; } = new();

    public OperationRateLimitingPolicy(string name)
    {
        Name = name;
    }
}

public class OperationRateLimitingRuleConfig
{
    public Type RuleType { get; set; } = typeof(FixedWindowRateLimitingRule);

    public TimeSpan Duration { get; set; }

    public int MaxCount { get; set; }

    public string? ErrorCode { get; set; }

    public string? Name { get; set; }

    public bool MultiTenancy { get; set; }

    public OperationRateLimitingPartitionType PartitionType { get; set; } = OperationRateLimitingPartitionType.Parameter;

    public string? PartitionResolverName { get; set; }
}
