namespace AbpAdmin.RateLimiting;

public interface IHasOperationRateLimitingParameter
{
    string? GetPartitionParameter();
}
