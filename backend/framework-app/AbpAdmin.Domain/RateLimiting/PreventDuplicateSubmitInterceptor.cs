using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Caching;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DistributedLocking;
using Volo.Abp.DynamicProxy;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;

namespace AbpAdmin.RateLimiting;

[Serializable]
public class DuplicateSubmitCacheItem
{
    public string? Token { get; set; }
}

public class PreventDuplicateSubmitInterceptor : AbpInterceptor, ITransientDependency
{
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(5);

    private readonly IDistributedCache<DuplicateSubmitCacheItem> _cache;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentTenant _currentTenant;
    private readonly IAbpDistributedLock _distributedLock;
    private readonly ILogger<PreventDuplicateSubmitInterceptor> _logger;

    public PreventDuplicateSubmitInterceptor(
        IDistributedCache<DuplicateSubmitCacheItem> cache,
        ICurrentUser currentUser,
        ICurrentTenant currentTenant,
        IAbpDistributedLock distributedLock,
        ILogger<PreventDuplicateSubmitInterceptor> logger)
    {
        _cache = cache;
        _currentUser = currentUser;
        _currentTenant = currentTenant;
        _distributedLock = distributedLock;
        _logger = logger;
    }

    public override async Task InterceptAsync(IAbpMethodInvocation invocation)
    {
        var attribute = invocation.Method.GetCustomAttribute<PreventDuplicateSubmitAttribute>(inherit: true);
        if (attribute == null)
        {
            await invocation.ProceedAsync();
            return;
        }

        var key = CalculateCacheKey(
            _currentUser.Id?.ToString(),
            invocation.Method,
            invocation.Arguments,
            attribute.Scope,
            attribute.ArgumentName);

        var lockKey = BuildLockKey(key);
        var token = Guid.NewGuid().ToString("N");
        await using (var handle = await _distributedLock.TryAcquireAsync(lockKey, LockTimeout))
        {
            if (handle == null)
            {
                throw new AbpException($"获取防重复提交分布式锁超时：{lockKey}");
            }

            var existing = await _cache.GetAsync(key);
            if (existing != null)
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.RateLimiting.DuplicateSubmit)
                    .WithData("IntervalSeconds", attribute.IntervalSeconds);
            }

            await _cache.SetAsync(
                key,
                new DuplicateSubmitCacheItem { Token = token },
                new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(attribute.IntervalSeconds)
                });
        }

        try
        {
            await invocation.ProceedAsync();
        }
        catch
        {
            if (attribute.DeleteKeyOnException)
            {
                await TryReleaseWindowAsync(key, lockKey, token);
            }

            throw;
        }
    }

    private async Task TryReleaseWindowAsync(string key, string lockKey, string token)
    {
        try
        {
            await using var handle = await _distributedLock.TryAcquireAsync(lockKey, LockTimeout);
            if (handle == null)
            {
                return;
            }

            var item = await _cache.GetAsync(key);
            if (item?.Token == token)
            {
                await _cache.RemoveAsync(key);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "防重复提交窗口释放失败，等待 TTL 自然过期：{Key}", key);
        }
    }

    private string BuildLockKey(string key)
    {
        return $"{key}:lock:{_currentTenant.Id?.ToString() ?? "host"}";
    }

    public static string CalculateCacheKey(
        string? userId,
        MethodInfo method,
        IReadOnlyList<object?> arguments,
        PreventDuplicateSubmitScope scope = PreventDuplicateSubmitScope.User,
        string? argumentName = null)
    {
        if (scope != PreventDuplicateSubmitScope.Argument && !string.IsNullOrEmpty(argumentName))
        {
            throw new ArgumentException("ArgumentName 仅在 Scope=Argument 时有效，其他作用域请移除该配置。");
        }

        var fingerprint = new StringBuilder();
        if (scope == PreventDuplicateSubmitScope.User)
        {
            fingerprint.Append(userId ?? "anonymous").Append('|');
        }

        fingerprint
            .Append(method.DeclaringType?.FullName)
            .Append('.')
            .Append(method.Name);

        if (scope == PreventDuplicateSubmitScope.Argument)
        {
            var businessKey = ResolveArgument(method, arguments, argumentName);
            if (businessKey == null)
            {
                throw new ArgumentException(
                    $"PreventDuplicateSubmit ArgumentName=\"{argumentName}\" 的实参为 null，业务键不允许为空。");
            }

            fingerprint.Append('[').Append(argumentName).Append('=')
                .Append(SerializeArgument(businessKey))
                .Append(']');
        }
        else
        {
            fingerprint.Append('(')
                .Append(string.Join(";", arguments.Select(SerializeArgument)))
                .Append(')');
        }

        var hash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint.ToString())));
        return "dupsubmit:" + hash;
    }

    private static object? ResolveArgument(MethodInfo method, IReadOnlyList<object?> arguments, string? argumentName)
    {
        if (string.IsNullOrWhiteSpace(argumentName))
        {
            throw new ArgumentException("PreventDuplicateSubmit Scope=Argument 时必须设置 ArgumentName。");
        }

        var parameters = method.GetParameters();
        for (var i = 0; i < parameters.Length; i++)
        {
            if (string.Equals(parameters[i].Name, argumentName, StringComparison.Ordinal))
            {
                return i < arguments.Count ? arguments[i] : null;
            }
        }

        throw new ArgumentException(
            $"PreventDuplicateSubmit ArgumentName=\"{argumentName}\" 不是方法 {method.DeclaringType?.Name}.{method.Name} 的参数。");
    }

    private static string SerializeArgument(object? argument)
    {
        if (argument == null)
        {
            return "<null>";
        }

        try
        {
            return JsonSerializer.Serialize(argument, argument.GetType());
        }
        catch (Exception)
        {
            return $"{argument.GetType().FullName}:{argument}";
        }
    }
}

public static class PreventDuplicateSubmitInterceptorRegistrar
{
    public static void RegisterIfNeeded(IOnServiceRegistredContext context)
    {
        if (ShouldIntercept(context.ImplementationType))
        {
            context.Interceptors.TryAdd<PreventDuplicateSubmitInterceptor>();
        }
    }

    private static bool ShouldIntercept(Type type)
    {
        if (DynamicProxyIgnoreTypes.Contains(type))
        {
            return false;
        }

        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (method.GetCustomAttribute<PreventDuplicateSubmitAttribute>(inherit: true) != null)
            {
                return true;
            }
        }

        return false;
    }
}
