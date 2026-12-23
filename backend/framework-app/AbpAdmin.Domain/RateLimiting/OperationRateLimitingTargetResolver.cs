using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.RateLimiting;

public class OperationRateLimitingTargetResolver : ITransientDependency
{
    private readonly ILogger<OperationRateLimitingTargetResolver> _logger;

    public OperationRateLimitingTargetResolver(ILogger<OperationRateLimitingTargetResolver> logger)
    {
        _logger = logger;
    }

    public virtual OperationRateLimitingAttribute? GetAttribute(MethodInfo? method)
    {
        if (method == null)
        {
            return null;
        }

        return method.GetCustomAttribute<OperationRateLimitingAttribute>(inherit: true)
            ?? method.DeclaringType?.GetCustomAttribute<OperationRateLimitingAttribute>(inherit: true);
    }

    public virtual string? ResolveParameter(
        IReadOnlyList<ParameterInfo> parameters,
        IDictionary<string, object?> argumentsByName,
        string targetName,
        string? policyName)
    {
        if (parameters.Count == 0 || argumentsByName.Count == 0)
        {
            return null;
        }

        var markedParams = parameters
            .Where(p => p.GetCustomAttribute<RateLimitingParameterAttribute>() != null)
            .ToList();

        if (markedParams.Count > 1)
        {
            throw new AbpException(
                $"{targetName} 标了多个 [RateLimitingParameter] 特性，一个方法只能标一个。");
        }

        if (markedParams.Count == 1 && argumentsByName.TryGetValue(markedParams[0].Name!, out var value))
        {
            return value?.ToString();
        }

        foreach (var parameter in parameters)
        {
            if (argumentsByName.TryGetValue(parameter.Name!, out var argValue) &&
                argValue is IHasOperationRateLimitingParameter hasParameter)
            {
                return hasParameter.GetPartitionParameter();
            }
        }

        _logger.LogWarning(
            "操作限流特性已应用到 {TargetName}，但未能从参数解析到分区值（策略：{PolicyName}）。分区将按 ClientIp 兜底。",
            targetName,
            policyName);

        return null;
    }
}
