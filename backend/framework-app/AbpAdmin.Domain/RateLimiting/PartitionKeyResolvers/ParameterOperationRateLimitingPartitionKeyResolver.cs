using System.Threading.Tasks;

namespace AbpAdmin.RateLimiting.PartitionKeyResolvers;

public class ParameterOperationRateLimitingPartitionKeyResolver : IOperationRateLimitingPartitionKeyResolver
{
    public Task<string?> ResolveAsync(OperationRateLimitingContext context)
    {
        return Task.FromResult(OperationRateLimitingPartitionKeys.Bound(context.Parameter));
    }
}
