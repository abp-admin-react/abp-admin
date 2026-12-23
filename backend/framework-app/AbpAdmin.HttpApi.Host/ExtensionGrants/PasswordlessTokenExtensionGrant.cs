using System.Threading.Tasks;
using AbpAdmin.Account;
using AbpAdmin.OpenIddict;
using AbpAdmin.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using Volo.Abp.OpenIddict.ExtensionGrantTypes;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace AbpAdmin.ExtensionGrants;

public class PasswordlessTokenExtensionGrant : ITokenExtensionGrant
{
    public const string ExtensionGrantName = AbpAdminOpenIddictDefaults.GrantTypes.Passwordless;

    public string Name => ExtensionGrantName;

    public async Task<IActionResult> HandleAsync(ExtensionGrantContext context)
    {
        var email = context.Request.GetParameter("email")?.ToString();
        var code = context.Request.GetParameter("code")?.ToString();
        var magicLinkToken = context.Request.GetParameter("magic_link_token")?.ToString();

        if (string.IsNullOrWhiteSpace(email))
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidRequest, "email is required");
        }

        if (string.IsNullOrWhiteSpace(code) && string.IsNullOrWhiteSpace(magicLinkToken))
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidRequest, "code or magic_link_token is required");
        }

        var passwordlessLoginManager = context.HttpContext.RequestServices.GetRequiredService<PasswordlessLoginManager>();

        IdentityUser? user;
        try
        {
            user = await passwordlessLoginManager.ValidateAndConsumeAsync(email, code, magicLinkToken);
        }
        catch (AbpAdminOperationRateLimitingException)
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Too many attempts, please retry later");
        }

        if (user == null)
        {
            return ExtensionGrantSupport.CreateErrorResult(OpenIddictConstants.Errors.InvalidGrant, "Invalid or expired credentials");
        }

        var userClaimsPrincipalFactory = context.HttpContext.RequestServices
            .GetRequiredService<IUserClaimsPrincipalFactory<IdentityUser>>();
        var claimsPrincipal = await userClaimsPrincipalFactory.CreateAsync(user);

        return await ExtensionGrantSupport.SignInWithScopesAsync(context, claimsPrincipal, stripOfflineAccess: false);
    }
}
