using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.HttpApi.ClientErrors;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IAbpAuthorizationExceptionHandler), typeof(DefaultAbpAuthorizationExceptionHandler))]
public class ClientErrorAuthorizationExceptionHandler : DefaultAbpAuthorizationExceptionHandler
{
    public override async Task HandleAsync(AbpAuthorizationException exception, HttpContext httpContext)
    {
        await base.HandleAsync(exception, httpContext);

        if (!ClientErrorRequestClassifier.IsControlled(httpContext) || httpContext.Response.HasStarted)
        {
            return;
        }

        var authenticated = httpContext.User.Identity?.IsAuthenticated == true;
        var status = authenticated ? StatusCodes.Status403Forbidden : StatusCodes.Status401Unauthorized;
        if (!httpContext.Request.Path.StartsWithSegments("/api") && httpContext.Response.StatusCode >= 400)
            status = httpContext.Response.StatusCode;

        var dispatcher = httpContext.RequestServices.GetRequiredService<ClientErrorHttpDispatcher>();
        await dispatcher.WriteKnownAsync(
            httpContext,
            authenticated ? ClientErrorCodes.Forbidden : ClientErrorCodes.AuthenticationRequired,
            status);
    }
}
