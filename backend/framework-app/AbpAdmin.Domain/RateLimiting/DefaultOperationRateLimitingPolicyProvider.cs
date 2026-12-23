using Microsoft.Extensions.Options;

namespace AbpAdmin.RateLimiting;

public class DefaultOperationRateLimitingPolicyProvider : IOperationRateLimitingPolicyProvider
{
    private readonly AbpAdminOperationRateLimitingOptions _options;

    public DefaultOperationRateLimitingPolicyProvider(IOptions<AbpAdminOperationRateLimitingOptions> options)
    {
        _options = options.Value;
    }

    public OperationRateLimitingPolicy? GetPolicy(string policyName)
    {
        return _options.Policies.TryGetValue(policyName, out var policy) ? policy : null;
    }
}
