using Microsoft.AspNetCore.Http;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Profile;

public class AvatarCachePolicyApplier : IAvatarCachePolicyApplier, ITransientDependency
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AvatarCachePolicyApplier(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public void Apply(string? etagVersion)
    {
        var response = _httpContextAccessor.HttpContext?.Response;
        if (response is null)
        {
            return;
        }

        response.Headers.CacheControl = AvatarCacheConsts.CacheControlHeaderValue;
        if (!string.IsNullOrWhiteSpace(etagVersion))
        {
            response.Headers.ETag = $"\"{etagVersion}\"";
        }
    }
}
