using System;
using AbpAdmin.Account;
using Microsoft.AspNetCore.Http;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin;

public class HttpContextCurrentAccessTokenProvider : ICurrentAccessTokenProvider, ITransientDependency
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpContextCurrentAccessTokenProvider(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public string? GetAccessToken()
    {
        var header = _httpContextAccessor.HttpContext?.Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header) ||
            !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return header["Bearer ".Length..].Trim();
    }
}
