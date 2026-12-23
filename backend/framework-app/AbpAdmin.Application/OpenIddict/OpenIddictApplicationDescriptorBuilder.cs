using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using Volo.Abp;
using Volo.Abp.OpenIddict.Applications;

namespace AbpAdmin.OpenIddict;

public static class OpenIddictApplicationDescriptorBuilder
{
    public static readonly ImmutableArray<string> StandardGrantTypePermissions =
    [
        OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode,
        OpenIddictConstants.Permissions.GrantTypes.Implicit,
        OpenIddictConstants.Permissions.GrantTypes.Password,
        OpenIddictConstants.Permissions.GrantTypes.ClientCredentials,
        OpenIddictConstants.Permissions.GrantTypes.RefreshToken,
        OpenIddictConstants.Permissions.GrantTypes.TokenExchange,
        OpenIddictConstants.Permissions.GrantTypes.DeviceCode
    ];

    public static AbpApplicationDescriptor Build(CreateOpenIddictApplicationDto input)
    {
        var descriptor = new AbpApplicationDescriptor();
        Apply(descriptor, input);
        return descriptor;
    }

    public static void Apply(AbpApplicationDescriptor descriptor, CreateOpenIddictApplicationDto input)
    {
        descriptor.ClientId = input.ClientId;
        descriptor.DisplayName = input.DisplayName;
        descriptor.ClientType = input.ClientType;
        descriptor.ApplicationType = input.ApplicationType;
        descriptor.ConsentType = input.ConsentType;
        descriptor.ClientUri = input.ClientUri;
        descriptor.LogoUri = input.LogoUri;
        descriptor.FrontChannelLogoutUri = ParseAbsoluteUri(input.FrontChannelLogoutUri, nameof(input.FrontChannelLogoutUri));

        descriptor.RedirectUris.Clear();
        foreach (var value in OpenIddictTextUtils.SplitList(input.RedirectUris))
        {
            descriptor.RedirectUris.Add(ParseAbsoluteUri(value, nameof(input.RedirectUris))!);
        }

        descriptor.PostLogoutRedirectUris.Clear();
        foreach (var value in OpenIddictTextUtils.SplitList(input.PostLogoutRedirectUris))
        {
            descriptor.PostLogoutRedirectUris.Add(ParseAbsoluteUri(value, nameof(input.PostLogoutRedirectUris))!);
        }

        ApplyCredentials(descriptor, input);
        ApplyFlowsEndpointsAndRequirements(descriptor, input);
    }

    private static void ApplyCredentials(AbpApplicationDescriptor descriptor, CreateOpenIddictApplicationDto input)
    {
        if (string.Equals(input.ClientType, OpenIddictConstants.ClientTypes.Public, StringComparison.OrdinalIgnoreCase))
        {
            if (!input.ClientSecret.IsNullOrWhiteSpace() || !input.JsonWebKeySet.IsNullOrWhiteSpace())
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.PublicClientCannotHaveCredentials);
            }

            descriptor.ClientSecret = null;
            descriptor.JsonWebKeySet = null;
            return;
        }

        if (!input.ClientSecret.IsNullOrWhiteSpace())
        {
            descriptor.ClientSecret = input.ClientSecret;
        }
        else if (input.ClientSecret is not null && input.ClientSecret.Length == 0)
        {
            if (descriptor.JsonWebKeySet?.Keys is not { Count: > 0 })
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.CannotRemoveLastCredential);
            }

            descriptor.ClientSecret = null;
        }

        if (input.JsonWebKeySet != null)
        {
            if (input.JsonWebKeySet.IsNullOrWhiteSpace())
            {
                if (descriptor.ClientSecret.IsNullOrEmpty())
                {
                    throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.CannotRemoveLastCredential);
                }

                descriptor.JsonWebKeySet = null;
            }
            else
            {
                descriptor.JsonWebKeySet = ParseJsonWebKeySet(input.JsonWebKeySet);
            }
        }

        if (descriptor.ClientSecret.IsNullOrEmpty() && descriptor.JsonWebKeySet?.Keys is not { Count: > 0 })
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.ConfidentialClientRequiresCredential);
        }
    }

    private static void ApplyFlowsEndpointsAndRequirements(
        AbpApplicationDescriptor descriptor, CreateOpenIddictApplicationDto input)
    {
        descriptor.Permissions.Clear();
        descriptor.Requirements.Clear();

        var allowAuthorizationCode = input.AllowAuthorizationCodeFlow || input.AllowHybridFlow;
        var allowImplicit = input.AllowImplicitFlow || input.AllowHybridFlow;

        if (allowAuthorizationCode)
        {
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.ResponseTypes.Code);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.Endpoints.Authorization);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.Endpoints.Token);
        }

        if (allowImplicit)
        {
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.GrantTypes.Implicit);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.ResponseTypes.IdToken);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.ResponseTypes.IdTokenToken);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.ResponseTypes.Token);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.Endpoints.Authorization);
        }

        if (input.AllowHybridFlow)
        {
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.ResponseTypes.CodeIdToken);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.ResponseTypes.CodeToken);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.ResponseTypes.CodeIdTokenToken);
        }

        void AddTokenGrant(bool enabled, string grant)
        {
            if (!enabled) return;
            descriptor.Permissions.Add(grant);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.Endpoints.Token);
        }

        AddTokenGrant(input.AllowPasswordFlow, OpenIddictConstants.Permissions.GrantTypes.Password);
        AddTokenGrant(input.AllowClientCredentialsFlow, OpenIddictConstants.Permissions.GrantTypes.ClientCredentials);
        AddTokenGrant(input.AllowRefreshTokenFlow, OpenIddictConstants.Permissions.GrantTypes.RefreshToken);
        AddTokenGrant(input.AllowTokenExchangeFlow, OpenIddictConstants.Permissions.GrantTypes.TokenExchange);

        if (input.AllowDeviceAuthorizationFlow)
        {
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.GrantTypes.DeviceCode);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.Endpoints.DeviceAuthorization);
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.Endpoints.Token);
        }

        if (input.EnableEndSessionEndpoint)
        {
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.Endpoints.EndSession);
        }

        if (input.EnablePushedAuthorizationEndpoint || input.RequirePushedAuthorization)
        {
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.Endpoints.PushedAuthorization);
        }

        var isPublicClient = string.Equals(
            input.ClientType, OpenIddictConstants.ClientTypes.Public, StringComparison.OrdinalIgnoreCase);
        if (input.RequirePkce || (isPublicClient && allowAuthorizationCode))
        {
            descriptor.Requirements.Add(OpenIddictConstants.Requirements.Features.ProofKeyForCodeExchange);
        }

        if (input.RequirePushedAuthorization)
        {
            descriptor.Requirements.Add(OpenIddictConstants.Requirements.Features.PushedAuthorizationRequests);
        }

        foreach (var scope in (input.Scopes ?? new List<string>()).Where(x => !x.IsNullOrWhiteSpace()).Distinct())
        {
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.Scope + scope.Trim());
        }

        foreach (var grantType in (input.ExtensionGrantTypes ?? new List<string>()).Where(x => !x.IsNullOrWhiteSpace()).Distinct())
        {
            descriptor.Permissions.Add(OpenIddictConstants.Permissions.Prefixes.GrantType + grantType.Trim());
        }
    }

    public static void ApplyTokenLifetimes(
        OpenIddictApplicationDescriptor descriptor, OpenIddictApplicationTokenLifetimeDto input)
    {
        descriptor.SetAccessTokenLifetime(ToTimeSpan(input.AccessTokenLifetime));
        descriptor.SetAuthorizationCodeLifetime(ToTimeSpan(input.AuthorizationCodeLifetime));
        descriptor.SetDeviceCodeLifetime(ToTimeSpan(input.DeviceCodeLifetime));
        descriptor.SetIdentityTokenLifetime(ToTimeSpan(input.IdentityTokenLifetime));
        descriptor.SetRefreshTokenLifetime(ToTimeSpan(input.RefreshTokenLifetime));
        descriptor.SetUserCodeLifetime(ToTimeSpan(input.UserCodeLifetime));
        descriptor.SetRequestTokenLifetime(ToTimeSpan(input.RequestTokenLifetime));
        descriptor.SetIssuedTokenLifetime(ToTimeSpan(input.IssuedTokenLifetime));
    }

    public static OpenIddictApplicationTokenLifetimeDto ToTokenLifetimeDto(
        IReadOnlyDictionary<string, string> settings)
    {
        return new OpenIddictApplicationTokenLifetimeDto
        {
            AccessTokenLifetime = GetSeconds(settings, OpenIddictConstants.Settings.TokenLifetimes.AccessToken),
            AuthorizationCodeLifetime = GetSeconds(settings, OpenIddictConstants.Settings.TokenLifetimes.AuthorizationCode),
            DeviceCodeLifetime = GetSeconds(settings, OpenIddictConstants.Settings.TokenLifetimes.DeviceCode),
            IdentityTokenLifetime = GetSeconds(settings, OpenIddictConstants.Settings.TokenLifetimes.IdentityToken),
            RefreshTokenLifetime = GetSeconds(settings, OpenIddictConstants.Settings.TokenLifetimes.RefreshToken),
            UserCodeLifetime = GetSeconds(settings, OpenIddictConstants.Settings.TokenLifetimes.UserCode),
            RequestTokenLifetime = GetSeconds(settings, OpenIddictConstants.Settings.TokenLifetimes.RequestToken),
            IssuedTokenLifetime = GetSeconds(settings, OpenIddictConstants.Settings.TokenLifetimes.IssuedToken)
        };
    }

    private static TimeSpan? ToTimeSpan(int? seconds)
    {
        return seconds is > 0 ? TimeSpan.FromSeconds(seconds.Value) : null;
    }

    private static int? GetSeconds(IReadOnlyDictionary<string, string> settings, string key)
    {
        if (settings.TryGetValue(key, out var value) &&
            TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var lifetime))
        {
            return (int)lifetime.TotalSeconds;
        }

        return null;
    }

    private static Uri? ParseAbsoluteUri(string? value, string fieldName)
    {
        if (value.IsNullOrWhiteSpace())
        {
            return null;
        }

        var trimmed = value.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (uri.IsFile && !trimmed.StartsWith("file:", StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.InvalidAbsoluteUri)
                .WithData("field", fieldName)
                .WithData("value", value);
        }

        return uri;
    }

    private static JsonWebKeySet ParseJsonWebKeySet(string json)
    {
        try
        {
            return new JsonWebKeySet(json);
        }
        catch (Exception exception) when (exception is ArgumentException or System.Text.Json.JsonException)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.InvalidJsonWebKeySet)
                .WithData("field", "JsonWebKeySet")
                .WithData("value", exception.Message);
        }
    }
}
