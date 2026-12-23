using System;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using OpenIddict.Server;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace AbpAdmin.OpenIddict;

public class IdentitySessionEndSignOutHandler : IOpenIddictServerHandler<ProcessSignOutContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<ProcessSignOutContext>()
            .UseScopedHandler<IdentitySessionEndSignOutHandler>()
            .SetType(OpenIddictServerHandlerType.Custom)
            .Build();

    private readonly IdentitySessionManager _sessionManager;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public IdentitySessionEndSignOutHandler(
        IdentitySessionManager sessionManager,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _sessionManager = sessionManager;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public virtual async ValueTask HandleAsync(ProcessSignOutContext context)
    {
        var idTokenHint = context.Transaction.Request?.IdTokenHint;
        if (string.IsNullOrWhiteSpace(idTokenHint))
        {
            return;
        }

        var sessionId = TryReadSessionIdFromJwtPayload(idTokenHint);
        if (sessionId.IsNullOrWhiteSpace())
        {
            return;
        }

        var session = await _sessionManager.FindBySessionIdAsync(sessionId!);
        if (session == null)
        {
            return;
        }

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        await _sessionManager.RevokeAsync(session.Id);
        await uow.CompleteAsync();
    }

    private static string? TryReadSessionIdFromJwtPayload(string jwt)
    {
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length < 2)
            {
                return null;
            }

            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            switch (payload.Length % 4)
            {
                case 2: payload += "=="; break;
                case 3: payload += "="; break;
            }

            using var document = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, AbpClaimTypes.SessionId, StringComparison.OrdinalIgnoreCase) &&
                    property.Value.ValueKind == JsonValueKind.String)
                {
                    return property.Value.GetString();
                }
            }

            return null;
        }
        catch (FormatException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
