using System.Threading.Tasks;

namespace AbpAdmin.RateLimiting;

public interface IOperationRateLimitingRule
{
    Task<OperationRateLimitingRuleResult> CheckAsync(OperationRateLimitingRuleContext context);

    Task IncrementAsync(OperationRateLimitingRuleContext context);

    Task<OperationRateLimitingStatus> GetStatusAsync(OperationRateLimitingRuleContext context);

    Task ResetAsync(OperationRateLimitingRuleContext context);
}
