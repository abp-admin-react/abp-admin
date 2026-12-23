using Microsoft.AspNetCore.Http;

namespace AbpAdmin.HttpApi.ClientErrors;

public static class ClientErrorRequestClassifier
{
    public static bool IsControlled(HttpContext httpContext)
    {
        var path = httpContext.Request.Path;
        return path.StartsWithSegments("/api")
               || path.StartsWithSegments("/connect")
               || path.StartsWithSegments("/v1")
               || path.StartsWithSegments("/signalr-hubs");
    }
}
