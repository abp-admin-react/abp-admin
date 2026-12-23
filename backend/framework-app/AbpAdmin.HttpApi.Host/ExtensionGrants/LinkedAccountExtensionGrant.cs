using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.OpenIddict;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.OpenIddict.ExtensionGrantTypes;
using Volo.Abp.Users;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace AbpAdmin.ExtensionGrants;

public class LinkedAccountExtensionGrant : ITokenExtensionGrant
{
    public const string ExtensionGrantName = AbpAdminOpenIddictDefaults.GrantTypes.LinkedAccount;

    public string Name => ExtensionGrantName;

    public async Task<IActionResult> HandleAsync(ExtensionGrantContext context)
    {
        var currentUser = context.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
        if (!currentUser.IsAuthenticated ||
            !Identity.EmployeeSessionGuard.IsDirectSignIn(currentUser) ||
            await Identity.EmployeeTicket.GrantSourceAsync(context.HttpContext) is not { } source)
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Authentication required");
        }

        var targetUserIdParam = context.Request.GetParameter("target_user_id")?.ToString();
        if (string.IsNullOrWhiteSpace(targetUserIdParam)
            || !Guid.TryParse(targetUserIdParam, out var targetUserId))
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidRequest, "target_user_id is required");
        }

        var currentUserId = currentUser.GetId();
        if (currentUserId == targetUserId)
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Target account is the current account");
        }

        var linkUserRepository = context.HttpContext.RequestServices
            .GetRequiredService<IIdentityLinkUserRepository>();
        var userManager = context.HttpContext.RequestServices.GetRequiredService<IdentityUserManager>();

        var currentTenantId = currentUser.TenantId;
        var links = await linkUserRepository.GetListAsync(
            new IdentityLinkUserInfo(currentUserId, currentTenantId));

        var link = links.FirstOrDefault(l =>
            (l.SourceUserId == currentUserId && l.SourceTenantId == currentTenantId && l.TargetUserId == targetUserId)
            || (l.TargetUserId == currentUserId && l.TargetTenantId == currentTenantId && l.SourceUserId == targetUserId));

        if (link == null)
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Accounts are not linked");
        }

        var targetTenantId = link.SourceUserId == targetUserId ? link.SourceTenantId : link.TargetTenantId;
        if (targetTenantId != currentTenantId)
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Accounts are not linked");
        }

        IdentityUser targetUser;
        try
        {
            targetUser = await userManager.GetByIdAsync(targetUserId);
        }
        catch (BusinessException)
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Target account not found");
        }

        var registry = context.HttpContext.RequestServices.GetRequiredService<Identity.EmployeeRegistry>();
        if (targetUser.TenantId != currentTenantId || !targetUser.IsActive || await userManager.IsLockedOutAsync(targetUser)
            || !await registry.CanLinkAccountAsync(currentUserId) || !await registry.CanLinkAccountAsync(targetUserId))
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Target account is inactive");
        }

        var userClaimsPrincipalFactory = context.HttpContext.RequestServices
            .GetRequiredService<IUserClaimsPrincipalFactory<IdentityUser>>();
        var claimsPrincipal = await userClaimsPrincipalFactory.CreateAsync(targetUser);

        claimsPrincipal.SetClaim(Identity.EmployeeRegistry.SwitchedAccountClaim, "true");
        claimsPrincipal.SetClaim(Identity.EmployeeRegistry.SourceClaim, source.Encode());
        return await ExtensionGrantSupport.SignInWithScopesAsync(context, claimsPrincipal, stripOfflineAccess: false);
    }
}
