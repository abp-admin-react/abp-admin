using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Users;

namespace AbpAdmin.RateLimiting.PartitionKeyResolvers;

public class PhoneNumberOperationRateLimitingPartitionKeyResolver : IOperationRateLimitingPartitionKeyResolver
{
    private readonly ICurrentUser _currentUser;

    public PhoneNumberOperationRateLimitingPartitionKeyResolver(ICurrentUser currentUser)
    {
        _currentUser = currentUser;
    }

    public Task<string?> ResolveAsync(OperationRateLimitingContext context)
    {
        var value = context.Parameter;
        if (string.IsNullOrWhiteSpace(value))
        {
            value = _currentUser.PhoneNumber;
        }
        if (value == null)
        {
            return Task.FromResult<string?>(null);
        }
        var normalized = new string(value.Where(c => char.IsDigit(c) || c == '+').ToArray());
        return Task.FromResult(OperationRateLimitingPartitionKeys.Bound(normalized));
    }
}
