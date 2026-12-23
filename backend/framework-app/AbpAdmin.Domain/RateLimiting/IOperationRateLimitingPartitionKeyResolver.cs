using System.Threading.Tasks;

namespace AbpAdmin.RateLimiting;

public interface IOperationRateLimitingPartitionKeyResolver
{
    Task<string?> ResolveAsync(OperationRateLimitingContext context);
}
