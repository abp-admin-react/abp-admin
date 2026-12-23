using System;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using Microsoft.AspNetCore.Http;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.HttpApi.ClientErrors;

[ExposeServices(typeof(IClientErrorProtocolAdapter))]
public class OAuthErrorProtocolAdapter : IClientErrorProtocolAdapter, ISingletonDependency
{
    public ErrorProtocol Protocol => ErrorProtocol.OAuth;

    public async Task<bool> TryWriteProtocolErrorAsync(
        HttpContext httpContext,
        ClientErrorHttpProjection projection,
        CancellationToken cancellationToken = default)
    {
        if (httpContext == null)
        {
            throw new ArgumentNullException(nameof(httpContext));
        }

        if (projection == null)
        {
            throw new ArgumentNullException(nameof(projection));
        }

        if (httpContext.Response.HasStarted)
        {
            return false;
        }

        httpContext.Response.Clear();
        httpContext.Response.StatusCode = projection.StatusCode;
        httpContext.Response.ContentType = "application/json; charset=utf-8";
        ClientErrorHttpHeaders.ApplyRetryAfter(httpContext.Response, projection.RetryAfterSeconds);

        if (projection.StatusCode == 401)
        {
            httpContext.Response.Headers["WWW-Authenticate"] = "Bearer";
        }

        var oauthError = new
        {
            error = MapToOAuthError(projection.Body.Kind),
            error_description = projection.Body.Message,
        };

        await httpContext.Response.WriteAsJsonAsync(oauthError, cancellationToken);
        return true;
    }

    private static string MapToOAuthError(PublicErrorKind kind)
    {
        return kind switch
        {
            PublicErrorKind.Authentication => "access_denied",
            PublicErrorKind.Forbidden => "access_denied",
            PublicErrorKind.RateLimited => "slow_down",
            _ => "server_error",
        };
    }
}

[ExposeServices(typeof(IClientErrorProtocolAdapter))]
public class AbpEnvelopeProtocolAdapter : IClientErrorProtocolAdapter, ISingletonDependency
{
    public ErrorProtocol Protocol => ErrorProtocol.AbpEnvelope;

    public Task<bool> TryWriteProtocolErrorAsync(
        HttpContext httpContext,
        ClientErrorHttpProjection projection,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(false);
    }
}

[ExposeServices(typeof(IClientErrorProtocolAdapter))]
public class SignalRProtocolAdapter : IClientErrorProtocolAdapter, ISingletonDependency
{
    public ErrorProtocol Protocol => ErrorProtocol.SignalR;

    public Task<bool> TryWriteProtocolErrorAsync(
        HttpContext httpContext,
        ClientErrorHttpProjection projection,
        CancellationToken cancellationToken = default)
    {
        if (httpContext.Response.HasStarted)
        {
            return Task.FromResult(true);
        }

        httpContext.Response.StatusCode = projection.StatusCode >= 400 ? projection.StatusCode : 500;
        return Task.FromResult(true);
    }
}

[ExposeServices(typeof(IClientErrorProtocolAdapter))]
public class GatewayErrorProtocolAdapter : IClientErrorProtocolAdapter, ISingletonDependency
{
    public ErrorProtocol Protocol => ErrorProtocol.Gateway;

    public async Task<bool> TryWriteProtocolErrorAsync(
        HttpContext httpContext,
        ClientErrorHttpProjection projection,
        CancellationToken cancellationToken = default)
    {
        if (httpContext.Response.HasStarted)
        {
            return true;
        }

        httpContext.Response.Clear();
        httpContext.Response.StatusCode = projection.StatusCode >= 400 ? projection.StatusCode : 500;
        httpContext.Response.ContentType = "application/json; charset=utf-8";
        ClientErrorHttpHeaders.ApplyRetryAfter(httpContext.Response, projection.RetryAfterSeconds);
        await httpContext.Response.WriteAsJsonAsync(
            new
            {
                error = "INTERNAL",
                message = projection.Body.Message,
            },
            cancellationToken);
        return true;
    }
}