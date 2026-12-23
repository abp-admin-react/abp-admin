using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace AbpAdmin.RateLimiting;

public class AbpAdminOperationRateLimitingOptions
{
    public bool IsEnabled { get; set; } = true;

    public TimeSpan LockTimeout { get; set; } = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, OperationRateLimitingPolicy> _policies = new();

    public IReadOnlyDictionary<string, OperationRateLimitingPolicy> Policies => _policies.ToImmutableDictionary();

    private readonly Dictionary<string, Type> _partitionKeyResolvers = new();

    public IReadOnlyDictionary<string, Type> PartitionKeyResolvers => _partitionKeyResolvers.ToImmutableDictionary();

    public AbpAdminOperationRateLimitingOptions AddPolicy(string name, Action<OperationRateLimitingPolicyBuilder> builder)
    {
        var policy = new OperationRateLimitingPolicy(name);
        builder(new OperationRateLimitingPolicyBuilder(policy));
        _policies[name] = policy;
        return this;
    }

    public AbpAdminOperationRateLimitingOptions ConfigurePolicy(string name, Action<OperationRateLimitingPolicyBuilder> builder)
    {
        if (!_policies.TryGetValue(name, out var policy))
        {
            throw new InvalidOperationException($"Operation rate limiting policy '{name}' is not registered. Use AddPolicy first.");
        }
        builder(new OperationRateLimitingPolicyBuilder(policy));
        return this;
    }

    public AbpAdminOperationRateLimitingOptions RemovePolicy(string name)
    {
        _policies.Remove(name);
        return this;
    }

    public AbpAdminOperationRateLimitingOptions AddPartitionKeyResolver(string name, Type resolverType)
    {
        if (!typeof(IOperationRateLimitingPartitionKeyResolver).IsAssignableFrom(resolverType))
        {
            throw new ArgumentException($"Type '{resolverType.FullName}' does not implement IOperationRateLimitingPartitionKeyResolver.", nameof(resolverType));
        }
        _partitionKeyResolvers[name] = resolverType;
        return this;
    }

    public AbpAdminOperationRateLimitingOptions ReplacePartitionKeyResolver(string name, Type resolverType)
        => AddPartitionKeyResolver(name, resolverType);
}
