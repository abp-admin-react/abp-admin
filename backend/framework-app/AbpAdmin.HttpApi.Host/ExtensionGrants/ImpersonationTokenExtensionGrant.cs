using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Account;
using AbpAdmin.OpenIddict;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Data;
using Volo.Abp.MultiTenancy;
using Volo.Abp.OpenIddict.ExtensionGrantTypes;
using Volo.Abp.Users;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace AbpAdmin.ExtensionGrants;

public class ImpersonationTokenExtensionGrant : ITokenExtensionGrant
{
    public const string ExtensionGrantName = AbpAdminOpenIddictDefaults.GrantTypes.Impersonation;

    public string Name => ExtensionGrantName;

    public async Task<IActionResult> HandleAsync(ExtensionGrantContext context)
    {
        var currentUser = context.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
        if (!currentUser.IsAuthenticated ||
            await Identity.EmployeeTicket.GrantSourceAsync(context.HttpContext) is not { } source)
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Authentication required");
        }

        var impersonationManager = context.HttpContext.RequestServices.GetRequiredService<ImpersonationManager>();

        var tenantIdParam = context.Request.GetParameter("tenant_id")?.ToString();
        var userIdParam = context.Request.GetParameter("user_id")?.ToString();
        var delegationIdParam = context.Request.GetParameter("delegation_id")?.ToString();

        if (string.IsNullOrWhiteSpace(tenantIdParam)
            && string.IsNullOrWhiteSpace(userIdParam)
            && string.IsNullOrWhiteSpace(delegationIdParam))
        {
            try
            {
                var originalUser = await impersonationManager.GetImpersonatorUserOrThrowAsync();
                return await SignInUserAsync(context, originalUser, null);
            }
            catch (AbpAuthorizationException)
            {
                return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "No impersonation session found");
            }
            catch (BusinessException)
            {
                return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Original user not found");
            }
        }

        if (!Identity.EmployeeSessionGuard.IsDirectSignIn(currentUser))
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Direct employee sign-in required");

        var authorizationService = context.HttpContext.RequestServices.GetRequiredService<IAuthorizationService>();

        ImpersonationTarget target;
        try
        {
            if (!string.IsNullOrWhiteSpace(delegationIdParam))
            {
                if (!Guid.TryParse(delegationIdParam, out var delegationId))
                {
                    return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidRequest, "Invalid delegation_id format");
                }

                target = await impersonationManager.CreateDelegationImpersonationAsync(delegationId);
            }
            else if (!string.IsNullOrWhiteSpace(userIdParam))
            {
                if (!Guid.TryParse(userIdParam, out var targetUserId))
                {
                    return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidRequest, "Invalid user_id format");
                }

                var authResult = await authorizationService.AuthorizeAsync(
                    context.HttpContext.User, AbpAdminPermissions.Impersonation.User);
                if (!authResult.Succeeded)
                {
                    return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Impersonation permission denied");
                }

                target = await impersonationManager.CreateUserImpersonationAsync(targetUserId);
            }
            else
            {
                if (!Guid.TryParse(tenantIdParam, out var targetTenantId))
                {
                    return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidRequest, "Invalid tenant_id format");
                }

                var authResult = await authorizationService.AuthorizeAsync(
                    context.HttpContext.User, AbpAdminPermissions.Impersonation.Tenant);
                if (!authResult.Succeeded)
                {
                    return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Impersonation permission denied");
                }

                target = await impersonationManager.CreateTenantImpersonationAsync(targetTenantId);
            }
        }
        catch (BusinessException ex)
        {
            context.HttpContext.RequestServices
                .GetRequiredService<ILogger<ImpersonationTokenExtensionGrant>>()
                .LogWarning(ex, "Impersonation grant failed. Code={Code}", ex.Code);
            return ExtensionGrantSupport.CreateErrorResult(
                OpenIddictConstants.Errors.InvalidGrant,
                "Impersonation failed");
        }

        target.ImpersonatorClaims.Add(new Claim(Identity.EmployeeRegistry.SourceClaim, source.Encode()));
        return await SignInUserAsync(context, target.User, target.ImpersonatorClaims);
    }

    private static async Task<IActionResult> SignInUserAsync(
        ExtensionGrantContext context,
        IdentityUser user,
        List<Claim>? impersonatorClaims)
    {
        var userClaimsPrincipalFactory = context.HttpContext.RequestServices
            .GetRequiredService<IUserClaimsPrincipalFactory<IdentityUser>>();

        var dataFilter = context.HttpContext.RequestServices.GetRequiredService<IDataFilter>();
        ClaimsPrincipal claimsPrincipal;
        using (dataFilter.Disable<IMultiTenant>())
        {
            claimsPrincipal = await userClaimsPrincipalFactory.CreateAsync(user);
        }

        if (impersonatorClaims != null)
        {
            foreach (var claim in impersonatorClaims)
            {
                claimsPrincipal.AddClaim(claim.Type, claim.Value);
            }
        }

        return await ExtensionGrantSupport.SignInWithScopesAsync(context, claimsPrincipal, stripOfflineAccess: true);
    }
}
