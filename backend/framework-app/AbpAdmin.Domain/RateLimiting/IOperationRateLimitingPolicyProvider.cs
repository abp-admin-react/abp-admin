namespace AbpAdmin.RateLimiting;

public interface IOperationRateLimitingPolicyProvider
{
    OperationRateLimitingPolicy? GetPolicy(string policyName);
}
