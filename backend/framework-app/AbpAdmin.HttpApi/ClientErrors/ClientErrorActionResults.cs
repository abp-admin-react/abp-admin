using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace AbpAdmin.HttpApi.ClientErrors;

public static class ClientErrorActionResults
{
    public static async Task<IActionResult> NotFoundAsync(HttpContext httpContext)
    {
        return await CreateAsync(httpContext, ClientErrorCodes.NotFound, StatusCodes.Status404NotFound);
    }

    public static async Task<IActionResult> ForbiddenAsync(HttpContext httpContext)
    {
        return await CreateAsync(httpContext, ClientErrorCodes.Forbidden, StatusCodes.Status403Forbidden);
    }

    public static IActionResult EmptyNotFound() => new NotFoundResult();

    public static IActionResult EmptyForbidden() => new ForbidResult();

    public static IActionResult FromProjection(ClientErrorHttpProjection? projection)
    {
        if (projection == null)
        {
            return new StatusCodeResult(StatusCodes.Status500InternalServerError);
        }

        return new ObjectResult(ClientErrorExceptionFilter.ToRemoteServiceErrorResponse(projection))
        {
            StatusCode = projection.StatusCode,
            ContentTypes = { "application/json" },
        };
    }

    private static async Task<IActionResult> CreateAsync(
        HttpContext httpContext,
        string internalCode,
        int statusCode)
    {
        var projector = httpContext.RequestServices.GetRequiredService<IClientErrorHttpProjector>();
        var projection = await projector.ProjectAsync(new ClientErrorHttpProjectionContext
        {
            HttpContext = httpContext,
            InternalCode = internalCode,
            HttpStatusCode = statusCode,
        });

        if (!httpContext.Response.HasStarted)
        {
            httpContext.Response.Clear();
            if (projection != null)
            {
                ClientErrorExceptionFilter.ApplyEnvelopeHeaders(httpContext, projection);
            }
        }

        return FromProjection(projection);
    }
}
