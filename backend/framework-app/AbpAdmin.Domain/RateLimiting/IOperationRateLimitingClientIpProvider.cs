namespace AbpAdmin.RateLimiting;

public interface IOperationRateLimitingClientIpProvider
{
    string? GetClientIpAddress();
}
