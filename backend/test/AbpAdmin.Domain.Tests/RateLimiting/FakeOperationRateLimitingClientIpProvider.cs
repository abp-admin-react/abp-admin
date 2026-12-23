using Volo.Abp.DependencyInjection;

namespace AbpAdmin.RateLimiting;

[Dependency(ReplaceServices = true)]
public class FakeOperationRateLimitingClientIpProvider : IOperationRateLimitingClientIpProvider, ISingletonDependency
{
    public static string? CurrentIp { get; set; } = "10.0.0.1";

    public string? GetClientIpAddress() => CurrentIp;
}
