using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace AbpAdmin.ClientErrors;

public sealed class ClientErrorHttpProjectionContext
{
    public required HttpContext HttpContext { get; init; }

    public Exception? Exception { get; init; }

    public string? InternalCode { get; init; }

    public int? HttpStatusCode { get; init; }

    public IReadOnlyDictionary<string, object?>? ExceptionData { get; init; }

    public int? RetryAfterSeconds { get; init; }

    public ErrorProtocol? ProtocolOverride { get; init; }

    public AdminErrorEndpointRegistration? EndpointRegistration { get; init; }

    public ClientErrorAudience EffectiveAudience { get; init; } = ClientErrorAudience.Public;

    public bool HasResponseStarted => HttpContext.Response.HasStarted;
}

public sealed class ClientErrorHttpProjection
{
    public required PublicErrorProjectionResult Body { get; init; }

    public required int StatusCode { get; init; }

    public int? RetryAfterSeconds { get; init; }
}

public interface IClientErrorHttpProjector
{
    ClientErrorHttpProjection? Project(ClientErrorHttpProjectionContext context);

    Task<ClientErrorHttpProjection?> ProjectAsync(ClientErrorHttpProjectionContext context);
}

public interface IClientErrorResponseWriter
{
    Task WriteAsync(HttpContext httpContext, ClientErrorHttpProjection projection, CancellationToken cancellationToken = default);
}
