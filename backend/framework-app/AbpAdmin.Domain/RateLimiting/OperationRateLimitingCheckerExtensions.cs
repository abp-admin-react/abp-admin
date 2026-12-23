using System.Threading.Tasks;

namespace AbpAdmin.RateLimiting;

public static class OperationRateLimitingCheckerExtensions
{
    public static Task CheckAsync(this IOperationRateLimitingChecker checker, string policyName, string? parameter = null)
        => checker.CheckAsync(policyName, new OperationRateLimitingContext { Parameter = parameter });

    public static Task<bool> IsAllowedAsync(this IOperationRateLimitingChecker checker, string policyName, string? parameter = null)
        => checker.IsAllowedAsync(policyName, new OperationRateLimitingContext { Parameter = parameter });

    public static Task<OperationRateLimitingStatus> GetStatusAsync(this IOperationRateLimitingChecker checker, string policyName, string? parameter = null)
        => checker.GetStatusAsync(policyName, new OperationRateLimitingContext { Parameter = parameter });

    public static Task ResetAsync(this IOperationRateLimitingChecker checker, string policyName, string? parameter = null)
        => checker.ResetAsync(policyName, new OperationRateLimitingContext { Parameter = parameter });
}
