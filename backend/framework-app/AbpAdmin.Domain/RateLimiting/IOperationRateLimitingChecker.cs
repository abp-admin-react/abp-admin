using System.Threading.Tasks;

namespace AbpAdmin.RateLimiting;

public interface IOperationRateLimitingChecker
{
    Task CheckAsync(string policyName, OperationRateLimitingContext context);

    Task<bool> IsAllowedAsync(string policyName, OperationRateLimitingContext context);

    Task<OperationRateLimitingStatus> GetStatusAsync(string policyName, OperationRateLimitingContext context);

    Task ResetAsync(string policyName, OperationRateLimitingContext context);
}
