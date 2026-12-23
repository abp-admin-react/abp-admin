using Volo.Abp.AspNetCore.WebClientInfo;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.RateLimiting;

public class WebClientInfoOperationRateLimitingClientIpProvider : IOperationRateLimitingClientIpProvider, ITransientDependency
{
    private readonly IWebClientInfoProvider _webClientInfoProvider;

    public WebClientInfoOperationRateLimitingClientIpProvider(IWebClientInfoProvider webClientInfoProvider)
    {
        _webClientInfoProvider = webClientInfoProvider;
    }

    public string? GetClientIpAddress()
    {
        return _webClientInfoProvider.ClientIpAddress;
    }
}
