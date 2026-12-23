using System;

namespace AbpAdmin.RateLimiting;

public class OperationRateLimitingRuleBuilder
{
    private readonly OperationRateLimitingRuleConfig _config;

    public OperationRateLimitingRuleBuilder(OperationRateLimitingRuleConfig config)
    {
        _config = config;
    }

    public OperationRateLimitingRuleBuilder WithFixedWindow(TimeSpan duration, int maxCount)
    {
        _config.RuleType = typeof(FixedWindowRateLimitingRule);
        _config.Duration = duration;
        _config.MaxCount = maxCount;
        return this;
    }

    public OperationRateLimitingRuleBuilder WithErrorCode(string errorCode)
    {
        _config.ErrorCode = errorCode;
        return this;
    }

    public OperationRateLimitingRuleBuilder WithName(string name)
    {
        _config.Name = name;
        return this;
    }

    public OperationRateLimitingRuleBuilder WithMultiTenancy()
    {
        _config.MultiTenancy = true;
        return this;
    }

    public OperationRateLimitingRuleBuilder PartitionByParameter() =>
        SetPartition(OperationRateLimitingPartitionType.Parameter);

    public OperationRateLimitingRuleBuilder PartitionByCurrentUser() =>
        SetPartition(OperationRateLimitingPartitionType.CurrentUser);

    public OperationRateLimitingRuleBuilder PartitionByCurrentTenant() =>
        SetPartition(OperationRateLimitingPartitionType.CurrentTenant);

    public OperationRateLimitingRuleBuilder PartitionByClientIp() =>
        SetPartition(OperationRateLimitingPartitionType.ClientIp);

    public OperationRateLimitingRuleBuilder PartitionByEmail() =>
        SetPartition(OperationRateLimitingPartitionType.Email);

    public OperationRateLimitingRuleBuilder PartitionByPhoneNumber() =>
        SetPartition(OperationRateLimitingPartitionType.PhoneNumber);

    public OperationRateLimitingRuleBuilder PartitionBy(string resolverName)
    {
        _config.PartitionResolverName = resolverName;
        return SetPartition(OperationRateLimitingPartitionType.Custom);
    }

    private OperationRateLimitingRuleBuilder SetPartition(OperationRateLimitingPartitionType type)
    {
        _config.PartitionType = type;
        return this;
    }
}
