using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DynamicProxy;

namespace AbpAdmin.RateLimiting;

public class OperationRateLimitingInterceptor : AbpInterceptor, ITransientDependency
{
    private readonly IOperationRateLimitingChecker _checker;
    private readonly OperationRateLimitingTargetResolver _targetResolver;

    public OperationRateLimitingInterceptor(
        IOperationRateLimitingChecker checker,
        OperationRateLimitingTargetResolver targetResolver)
    {
        _checker = checker;
        _targetResolver = targetResolver;
    }

    public override async Task InterceptAsync(IAbpMethodInvocation invocation)
    {
        var attribute = _targetResolver.GetAttribute(invocation.Method);
        if (attribute == null)
        {
            await invocation.ProceedAsync();
            return;
        }

        var argumentsByName = new Dictionary<string, object?>(StringComparer.Ordinal);
        var parameters = invocation.Method.GetParameters();
        var arguments = invocation.Arguments;
        for (var i = 0; i < parameters.Length && i < arguments.Length; i++)
        {
            argumentsByName[parameters[i].Name!] = arguments[i];
        }

        var targetName = $"{invocation.Method.DeclaringType?.Name}.{invocation.Method.Name}";
        var parameter = _targetResolver.ResolveParameter(parameters, argumentsByName, targetName, attribute.PolicyName);

        var context = new OperationRateLimitingContext
        {
            Parameter = parameter
        };

        await _checker.CheckAsync(attribute.PolicyName, context);
        await invocation.ProceedAsync();
    }
}
