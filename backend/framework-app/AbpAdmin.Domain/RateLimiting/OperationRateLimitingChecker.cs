using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.RateLimiting;

public class OperationRateLimitingChecker : IOperationRateLimitingChecker
{
    private readonly IOperationRateLimitingPolicyProvider _policyProvider;
    private readonly IServiceProvider _serviceProvider;
    private readonly ICurrentTenant _currentTenant;
    private readonly AbpAdminOperationRateLimitingOptions _options;

    public OperationRateLimitingChecker(
        IOperationRateLimitingPolicyProvider policyProvider,
        IServiceProvider serviceProvider,
        ICurrentTenant currentTenant,
        IOptions<AbpAdminOperationRateLimitingOptions> options)
    {
        _policyProvider = policyProvider;
        _serviceProvider = serviceProvider;
        _currentTenant = currentTenant;
        _options = options.Value;
    }

    public async Task CheckAsync(string policyName, OperationRateLimitingContext context)
    {
        if (!_options.IsEnabled)
        {
            return;
        }

        var policy = GetPolicyOrThrow(policyName);
        var ruleContexts = await BuildRuleContextsAsync(policy, context);

        (OperationRateLimitingRuleConfig Config, OperationRateLimitingRuleResult Result)? firstDenial = null;
        foreach (var (config, ruleContext, rule) in ruleContexts)
        {
            var result = await rule.CheckAsync(ruleContext);
            if (!result.IsAllowed)
            {
                firstDenial ??= (config, result);
            }
        }

        if (firstDenial is { } denied)
        {
            throw CreateException(policyName, denied.Config, denied.Result, context);
        }

        foreach (var (_, ruleContext, rule) in ruleContexts)
        {
            await rule.IncrementAsync(ruleContext);
        }
    }

    public async Task<bool> IsAllowedAsync(string policyName, OperationRateLimitingContext context)
    {
        if (!_options.IsEnabled)
        {
            return true;
        }

        var policy = GetPolicyOrThrow(policyName);
        var ruleContexts = await BuildRuleContextsAsync(policy, context);

        foreach (var (_, ruleContext, rule) in ruleContexts)
        {
            var result = await rule.CheckAsync(ruleContext);
            if (!result.IsAllowed)
            {
                return false;
            }
        }

        return true;
    }

    public async Task<OperationRateLimitingStatus> GetStatusAsync(string policyName, OperationRateLimitingContext context)
    {
        if (!_options.IsEnabled)
        {
            return UnlimitedStatus();
        }

        var policy = GetPolicyOrThrow(policyName);
        var ruleContexts = await BuildRuleContextsAsync(policy, context);

        OperationRateLimitingStatus? mostRestrictive = null;
        foreach (var (config, ruleContext, rule) in ruleContexts)
        {
            var status = await rule.GetStatusAsync(ruleContext);
            status.MaxCount = config.MaxCount;

            if (mostRestrictive == null ||
                (!status.IsAllowed && mostRestrictive.IsAllowed) ||
                (status.IsAllowed == mostRestrictive.IsAllowed && status.RemainingCount < mostRestrictive.RemainingCount))
            {
                mostRestrictive = status;
            }
        }

        return mostRestrictive ?? UnlimitedStatus();
    }

    private static OperationRateLimitingStatus UnlimitedStatus() => new()
    {
        IsAllowed = true,
        RemainingCount = int.MaxValue,
        MaxCount = int.MaxValue
    };

    public async Task ResetAsync(string policyName, OperationRateLimitingContext context)
    {
        var policy = GetPolicyOrThrow(policyName);
        var ruleContexts = await BuildRuleContextsAsync(policy, context);

        foreach (var (_, ruleContext, rule) in ruleContexts)
        {
            await rule.ResetAsync(ruleContext);
        }
    }

    private OperationRateLimitingPolicy GetPolicyOrThrow(string policyName)
    {
        var policy = _policyProvider.GetPolicy(policyName);
        if (policy == null)
        {
            throw new AbpException($"操作限流策略 '{policyName}' 未注册。请在 AbpAdminOperationRateLimitingOptions 中通过 AddPolicy 注册。");
        }
        return policy;
    }

    private async Task<List<(OperationRateLimitingRuleConfig Config, OperationRateLimitingRuleContext Context, IOperationRateLimitingRule Rule)>> BuildRuleContextsAsync(
        OperationRateLimitingPolicy policy,
        OperationRateLimitingContext context)
    {
        var result = new List<(OperationRateLimitingRuleConfig, OperationRateLimitingRuleContext, IOperationRateLimitingRule)>();

        foreach (var ruleConfig in policy.Rules)
        {
            var partitionKey = await ResolvePartitionKeyAsync(ruleConfig, context);
            var ruleKey = GetRuleKey(ruleConfig);
            var cacheKey = await BuildCacheKeyAsync(policy.Name, ruleKey, partitionKey, ruleConfig.MultiTenancy);

            var ruleContext = new OperationRateLimitingRuleContext
            {
                Context = context,
                RuleConfig = ruleConfig,
                CacheKey = cacheKey
            };

            var rule = (IOperationRateLimitingRule)_serviceProvider.GetRequiredService(ruleConfig.RuleType);
            result.Add((ruleConfig, ruleContext, rule));
        }

        return result;
    }

    private async Task<string?> ResolvePartitionKeyAsync(OperationRateLimitingRuleConfig ruleConfig, OperationRateLimitingContext context)
    {
        IOperationRateLimitingPartitionKeyResolver resolver;

        if (ruleConfig.PartitionType == OperationRateLimitingPartitionType.Custom)
        {
            if (ruleConfig.PartitionResolverName == null)
            {
                throw new AbpException("PartitionType 为 Custom 时 PartitionResolverName 不能为空。");
            }
            if (!_options.PartitionKeyResolvers.TryGetValue(ruleConfig.PartitionResolverName, out var resolverType))
            {
                throw new AbpException($"具名分区解析器 '{ruleConfig.PartitionResolverName}' 未注册。请在 AbpAdminOperationRateLimitingOptions 中通过 AddPartitionKeyResolver 注册。");
            }
            resolver = (IOperationRateLimitingPartitionKeyResolver)_serviceProvider.GetRequiredService(resolverType);
        }
        else
        {
            resolver = ruleConfig.PartitionType switch
            {
                OperationRateLimitingPartitionType.Parameter => _serviceProvider.GetRequiredService<PartitionKeyResolvers.ParameterOperationRateLimitingPartitionKeyResolver>(),
                OperationRateLimitingPartitionType.CurrentUser => _serviceProvider.GetRequiredService<PartitionKeyResolvers.CurrentUserOperationRateLimitingPartitionKeyResolver>(),
                OperationRateLimitingPartitionType.CurrentTenant => _serviceProvider.GetRequiredService<PartitionKeyResolvers.CurrentTenantOperationRateLimitingPartitionKeyResolver>(),
                OperationRateLimitingPartitionType.ClientIp => _serviceProvider.GetRequiredService<PartitionKeyResolvers.ClientIpOperationRateLimitingPartitionKeyResolver>(),
                OperationRateLimitingPartitionType.Email => _serviceProvider.GetRequiredService<PartitionKeyResolvers.EmailOperationRateLimitingPartitionKeyResolver>(),
                OperationRateLimitingPartitionType.PhoneNumber => _serviceProvider.GetRequiredService<PartitionKeyResolvers.PhoneNumberOperationRateLimitingPartitionKeyResolver>(),
                _ => throw new AbpException($"未知的分区类型：{ruleConfig.PartitionType}")
            };
        }

        return await resolver.ResolveAsync(context);
    }

    private static string GetRuleKey(OperationRateLimitingRuleConfig ruleConfig)
    {
        return ruleConfig.Name
            ?? $"{ruleConfig.Duration.TotalSeconds}:{ruleConfig.MaxCount}:{ruleConfig.PartitionType}";
    }

    private async Task<string> BuildCacheKeyAsync(string policyName, string ruleKey, string? partitionKey, bool multiTenancy)
    {
        var partition = partitionKey;
        if (partition == null)
        {
            partition = await _serviceProvider
                .GetRequiredService<PartitionKeyResolvers.ClientIpOperationRateLimitingPartitionKeyResolver>()
                .ResolveAsync(new OperationRateLimitingContext());
            partition ??= "unknown";
        }

        partition = OperationRateLimitingPartitionKeys.Bound(partition);

        if (multiTenancy)
        {
            var tenantId = _currentTenant.Id?.ToString() ?? "host";
            return $"orl:t:{tenantId}:{policyName}:{ruleKey}:{partition}";
        }
        return $"orl:{policyName}:{ruleKey}:{partition}";
    }

    private AbpAdminOperationRateLimitingException CreateException(
        string policyName,
        OperationRateLimitingRuleConfig ruleConfig,
        OperationRateLimitingRuleResult result,
        OperationRateLimitingContext context)
    {
        var exception = new AbpAdminOperationRateLimitingException(result.ErrorCode!);

        exception.Data["PolicyName"] = policyName;
        exception.Data["MaxCount"] = ruleConfig.MaxCount;
        exception.Data["CurrentCount"] = ruleConfig.MaxCount - result.RemainingCount;
        exception.Data["RemainingCount"] = result.RemainingCount;
        exception.Data["RetryAfterSeconds"] = result.RetryAfter?.TotalSeconds;
        exception.Data["RetryAfterMinutes"] = result.RetryAfter?.TotalMinutes;
        exception.Data["RetryAfter"] = result.RetryAfter?.ToString();
        exception.Data["WindowDurationSeconds"] = ruleConfig.Duration.TotalSeconds;
        exception.Data["WindowDescription"] = result.WindowDescription;
        exception.Data["RuleDetails"] = $"{ruleConfig.PartitionType} 分区，{result.WindowDescription}";

        foreach (var (key, value) in context.ExtraProperties)
        {
            exception.Data[key] = value;
        }

        return exception;
    }
}
