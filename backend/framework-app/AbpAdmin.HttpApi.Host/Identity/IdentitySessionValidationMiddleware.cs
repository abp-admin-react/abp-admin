using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.HttpApi.ClientErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace AbpAdmin.Identity;

public class IdentitySessionValidationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public IdentitySessionValidationMiddleware(
        RequestDelegate next,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _next = next;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public async Task InvokeAsync(
        HttpContext context,
        ICurrentUser currentUser,
        IdentitySessionManager sessionManager)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (path.StartsWith("/connect/", System.StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/Account/", System.StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        if (currentUser.IsAuthenticated)
        {
            if (currentUser.Id.HasValue && !await EmployeeTicket.IsCurrentAsync(context, context.User))
            {
                await context.RequestServices.GetRequiredService<ClientErrorHttpDispatcher>()
                    .WriteKnownAsync(context, ClientErrorCodes.AuthenticationRequired, StatusCodes.Status401Unauthorized);
                return;
            }

            var sessionId = currentUser.FindClaim(AbpClaimTypes.SessionId)?.Value;
            if (!string.IsNullOrWhiteSpace(sessionId))
            {
                using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
                var session = await sessionManager.FindBySessionIdAsync(sessionId);
                if (session == null || session.UserId != currentUser.Id)
                {
                    var dispatcher = context.RequestServices.GetRequiredService<ClientErrorHttpDispatcher>();
                    await dispatcher.WriteKnownAsync(
                        context,
                        ClientErrorCodes.AuthenticationRequired,
                        StatusCodes.Status401Unauthorized);
                    return;
                }

                await sessionManager.TouchIfStaleAsync(session);
                await uow.CompleteAsync();
            }
        }

        await _next(context);
    }
}
