using System;
using System.Threading.Tasks;
using AbpAdmin.Localization;
using AbpAdmin.Tenants;
using Microsoft.Extensions.Localization;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace AbpAdmin.OpenIddict;

// 外部约束：OpenIddict 请求验证早于租户解析。修改风险：不在 ProcessSignIn 核对签发身份会让换票或续期误用请求租户。
public class TenantActivationOpenIddictServerHandler :
    IOpenIddictServerHandler<ProcessSignInContext>,
    IScopedDependency
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<ProcessSignInContext>()
            .UseScopedHandler<TenantActivationOpenIddictServerHandler>()
            .SetOrder(OpenIddictServerHandlers.ValidateSignInDemand.Descriptor.Order + 500)
            .SetType(OpenIddictServerHandlerType.Custom)
            .Build();

    private readonly ICurrentTenant _currentTenant;
    private readonly TenantActivationChecker _activationChecker;
    private readonly IStringLocalizer<AbpAdminResource> _localizer;

    public TenantActivationOpenIddictServerHandler(
        ICurrentTenant currentTenant,
        TenantActivationChecker activationChecker,
        IStringLocalizer<AbpAdminResource> localizer)
    {
        _currentTenant = currentTenant;
        _activationChecker = activationChecker;
        _localizer = localizer;
    }

    public virtual async ValueTask HandleAsync(ProcessSignInContext context)
    {
        var tenantClaim = context.Principal?.FindFirst(AbpClaimTypes.TenantId)?.Value;
        var tenantId = Guid.TryParse(tenantClaim, out var target) ? target : _currentTenant.Id;
        if (tenantId == null) return;
        try
        {
            await _activationChecker.CheckAsync(tenantId.Value);
        }
        catch (BusinessException ex) when (ex.Code != null)
        {
            context.Reject(OpenIddictConstants.Errors.AccessDenied, _localizer[ex.Code]);
        }
    }
}
