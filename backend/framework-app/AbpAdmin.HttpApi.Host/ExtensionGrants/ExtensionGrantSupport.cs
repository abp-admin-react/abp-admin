using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using Volo.Abp.OpenIddict;
using Volo.Abp.OpenIddict.ExtensionGrantTypes;
using SignInResult = Microsoft.AspNetCore.Mvc.SignInResult;

namespace AbpAdmin.ExtensionGrants;

internal static class ExtensionGrantSupport
{
    public static readonly ImmutableArray<string> DefaultScopesWithOfflineAccess =
        new[] { "AbpAdmin", "profile", "roles", "email", "phone", "offline_access" }.ToImmutableArray();

    public static readonly ImmutableArray<string> DefaultScopesWithoutOfflineAccess =
        new[] { "AbpAdmin", "profile", "roles", "email", "phone" }.ToImmutableArray();

    public static ForbidResult CreateErrorResult(string error, string? errorDescription = null)
    {
        var properties = new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
            [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = errorDescription
        }!);

        return new ForbidResult(
            new[] { OpenIddictServerAspNetCoreDefaults.AuthenticationScheme },
            properties);
    }

    public static ImmutableArray<string> GetScopes(ExtensionGrantContext context, bool stripOfflineAccess)
    {
        var scopes = context.Request.GetScopes();
        if (stripOfflineAccess)
        {
            scopes = scopes
                .Where(scope => !string.Equals(scope, "offline_access", StringComparison.OrdinalIgnoreCase))
                .ToImmutableArray();
        }

        return scopes.Any()
            ? scopes
            : stripOfflineAccess ? DefaultScopesWithoutOfflineAccess : DefaultScopesWithOfflineAccess;
    }

    public static async Task<IEnumerable<string>> GetResourcesAsync(
        ExtensionGrantContext context,
        ImmutableArray<string> scopes)
    {
        var resources = new List<string>();
        if (!scopes.Any())
        {
            return resources;
        }

        await foreach (var resource in context.HttpContext.RequestServices
            .GetRequiredService<IOpenIddictScopeManager>()
            .ListResourcesAsync(scopes))
        {
            resources.Add(resource);
        }

        return resources;
    }

    public static async Task<IActionResult> SignInWithScopesAsync(
        ExtensionGrantContext context,
        ClaimsPrincipal claimsPrincipal,
        bool stripOfflineAccess)
    {
        var scopes = GetScopes(context, stripOfflineAccess);
        claimsPrincipal.SetScopes(scopes);
        claimsPrincipal.SetResources(await GetResourcesAsync(context, scopes));

        await context.HttpContext.RequestServices
            .GetRequiredService<AbpOpenIddictClaimsPrincipalManager>()
            .HandleAsync(context.Request, claimsPrincipal);

        return new SignInResult(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, claimsPrincipal);
    }
}
