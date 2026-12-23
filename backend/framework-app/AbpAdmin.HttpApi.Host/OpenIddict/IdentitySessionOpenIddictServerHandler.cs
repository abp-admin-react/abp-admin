using System;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using Microsoft.AspNetCore.Http;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace AbpAdmin.OpenIddict;

public class IdentitySessionOpenIddictServerHandler : IOpenIddictServerHandler<ProcessSignInContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<ProcessSignInContext>()
            .UseScopedHandler<IdentitySessionOpenIddictServerHandler>()
            .SetOrder(TenantActivationOpenIddictServerHandler.Descriptor.Order + 100)
            .SetType(OpenIddictServerHandlerType.Custom)
            .Build();

    private readonly IdentitySessionManager _sessionManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly ICurrentTenant _currentTenant;

    public IdentitySessionOpenIddictServerHandler(
        IdentitySessionManager sessionManager,
        IHttpContextAccessor httpContextAccessor,
        ICurrentTenant currentTenant, IUnitOfWorkManager unitOfWorkManager)
    {
        _currentTenant = currentTenant;
        _sessionManager = sessionManager;
        _httpContextAccessor = httpContextAccessor;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public virtual async ValueTask HandleAsync(ProcessSignInContext context)
    {
        if (context.Principal?.Identity?.IsAuthenticated != true)
        {
            return;
        }

        if (context.Transaction.Request?.IsClientCredentialsGrantType() == true) return;
        var userIdValue = context.Principal.FindFirstValue(AbpClaimTypes.UserId)
                          ?? context.Principal.FindFirstValue(ClaimTypes.NameIdentifier)
                          ?? context.Principal.FindFirstValue(OpenIddictConstants.Claims.Subject);
        var presentedVersion = context.Principal.FindFirstValue(EmployeeRegistry.VersionClaim);
        var existingSessionId = context.Principal.FindFirstValue(AbpClaimTypes.SessionId);
        var refresh = context.Transaction.Request?.IsRefreshTokenGrantType() == true;
        var http = _httpContextAccessor.HttpContext;
        if (http == null || !Guid.TryParse(userIdValue, out var userId) ||
            refresh && (string.IsNullOrEmpty(presentedVersion) || string.IsNullOrWhiteSpace(existingSessionId)) ||
            await EmployeeTicket.GetVersionAsync(http, context.Principal) is not { } current ||
            presentedVersion != null && presentedVersion != current.ToString("N"))
        {
            context.Reject(OpenIddictConstants.Errors.InvalidGrant, "Employee access is unavailable.");
            return;
        }
        context.Principal.FindFirst(EmployeeRegistry.SourceClaim)?
            .SetDestinations(OpenIddictConstants.Destinations.AccessToken);
        context.Principal.FindFirst(EmployeeRegistry.SwitchedAccountClaim)?
            .SetDestinations(OpenIddictConstants.Destinations.AccessToken);
        context.Principal.SetClaim(EmployeeRegistry.VersionClaim, current.ToString("N"));
        context.Principal.FindFirst(EmployeeRegistry.VersionClaim)!
            .SetDestinations(OpenIddictConstants.Destinations.AccessToken);

        if (EmployeeTicket.Read(context.Principal) is not { } target)
        {
            context.Reject(OpenIddictConstants.Errors.InvalidGrant, "Employee identity is unavailable.");
            return;
        }
        using var tenant = _currentTenant.Change(target.TenantId);
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var ip = http.Connection.RemoteIpAddress?.ToString();
        var userAgent = http?.Request.Headers.UserAgent.ToString();
        if (userAgent?.Length > 256)
        {
            userAgent = userAgent[..256];
        }

        var device = IdentitySessionDeviceResolver.Resolve(
            context.Transaction.Request?.GetParameter(IdentitySessionDeviceResolver.DeviceParameterName)?.ToString());

        IdentitySession? session;
        if (existingSessionId.IsNullOrWhiteSpace())
        {
            session = await _sessionManager.CreateAsync(
                userId,
                Guid.NewGuid().ToString("N"),
                device,
                userAgent,
                context.ClientId,
                ip);
        }
        else
        {
            session = await _sessionManager.RenewAsync(
                userId,
                existingSessionId,
                ip);
            if (session == null)
            {
                await uow.CompleteAsync();
                context.Reject(
                    OpenIddictConstants.Errors.InvalidGrant,
                    "The identity session associated with this token has been revoked.");
                return;
            }
        }

        var identity = context.Principal.Identity as ClaimsIdentity;
        if (identity != null && !identity.HasClaim(AbpClaimTypes.SessionId, session.SessionId))
        {
            // 外部约束：OpenIddict 会剔除未指定目标的声明。修改风险：缺少 session_id 会使访问令牌无法关联已撤销的会话。
            identity.AddClaim(new Claim(AbpClaimTypes.SessionId, session.SessionId)
                .SetDestinations(OpenIddictConstants.Destinations.AccessToken,
                                 OpenIddictConstants.Destinations.IdentityToken));
        }

        await uow.CompleteAsync();
    }
}
