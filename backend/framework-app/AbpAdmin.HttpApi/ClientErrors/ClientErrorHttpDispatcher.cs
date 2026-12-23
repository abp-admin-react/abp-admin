using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http;

namespace AbpAdmin.HttpApi.ClientErrors;

public class ClientErrorHttpDispatcher : ITransientDependency
{
    private readonly ILogger<ClientErrorHttpDispatcher> _logger;

    public ClientErrorHttpDispatcher(ILogger<ClientErrorHttpDispatcher>? logger = null)
    {
        _logger = logger ?? NullLogger<ClientErrorHttpDispatcher>.Instance;
    }

    public Task WriteAsync(HttpContext httpContext, Exception? exception)
    {
        return WriteCoreAsync(httpContext, new ClientErrorHttpProjectionContext
        {
            HttpContext = httpContext,
            Exception = exception,
        });
    }

    public Task WriteKnownAsync(
        HttpContext httpContext,
        string? internalCode,
        int statusCode,
        IReadOnlyDictionary<string, object?>? exceptionData = null,
        int? retryAfterSeconds = null,
        ErrorProtocol? protocolOverride = null)
    {
        return WriteCoreAsync(httpContext, new ClientErrorHttpProjectionContext
        {
            HttpContext = httpContext,
            InternalCode = internalCode,
            HttpStatusCode = statusCode,
            ExceptionData = exceptionData,
            RetryAfterSeconds = retryAfterSeconds,
            ProtocolOverride = protocolOverride,
        });
    }

    private async Task WriteCoreAsync(HttpContext httpContext, ClientErrorHttpProjectionContext projectionContext)
    {
        if (httpContext.Response.HasStarted)
        {
            _logger.LogWarning(
                "错误响应已开始，中间件路径不再追加 JSON。Path={Path}",
                httpContext.Request.Path.Value);
            return;
        }

        var projector = httpContext.RequestServices.GetRequiredService<IClientErrorHttpProjector>();
        var projection = await projector.ProjectAsync(projectionContext);
        if (projection == null)
        {
            return;
        }

        var protocol = projectionContext.ProtocolOverride
                       ?? httpContext.RequestServices.GetService<IControlledProtocolRegistry>()
                           ?.FindMatch(httpContext.Request.Method, httpContext.Request.Path.Value ?? string.Empty)
                           ?.Protocol;

        if (protocol is { } selected && selected != ErrorProtocol.AbpEnvelope)
        {
            var adapter = httpContext.RequestServices
                .GetServices<IClientErrorProtocolAdapter>()
                .FirstOrDefault(a => a.Protocol == selected);
            if (adapter != null
                && await adapter.TryWriteProtocolErrorAsync(
                    httpContext,
                    projection,
                    httpContext.RequestAborted))
            {
                return;
            }
        }

        if (!httpContext.Response.Headers.ContainsKey(AbpHttpConsts.AbpErrorFormat))
        {
            httpContext.Response.Headers.Append(AbpHttpConsts.AbpErrorFormat, "true");
        }

        var writer = httpContext.RequestServices.GetRequiredService<IClientErrorResponseWriter>();
        await writer.WriteAsync(httpContext, projection, httpContext.RequestAborted);
    }
}
