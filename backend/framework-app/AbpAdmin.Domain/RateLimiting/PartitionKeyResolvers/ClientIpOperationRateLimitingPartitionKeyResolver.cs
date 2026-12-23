using System.Threading.Tasks;

namespace AbpAdmin.RateLimiting.PartitionKeyResolvers;

public class ClientIpOperationRateLimitingPartitionKeyResolver : IOperationRateLimitingPartitionKeyResolver
{
    private readonly IOperationRateLimitingClientIpProvider _clientIpProvider;

    public ClientIpOperationRateLimitingPartitionKeyResolver(IOperationRateLimitingClientIpProvider clientIpProvider)
    {
        _clientIpProvider = clientIpProvider;
    }

    public Task<string?> ResolveAsync(OperationRateLimitingContext context)
    {
        return Task.FromResult(_clientIpProvider.GetClientIpAddress());
    }
}
