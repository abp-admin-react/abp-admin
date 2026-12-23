using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using OpenIddict.Abstractions;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.OpenIddict;
using Volo.Abp.OpenIddict.Applications;
using Volo.Abp.OpenIddict.Scopes;
using Volo.Abp.Uow;

namespace AbpAdmin.OpenIddict;

public class OpenIddictDataSeedContributor : OpenIddictDataSeedContributorBase, IDataSeedContributor, ITransientDependency
{
    private readonly IAbpApplicationManager _applicationManager;

    public OpenIddictDataSeedContributor(
        IConfiguration configuration,
        IOpenIddictApplicationRepository openIddictApplicationRepository,
        IAbpApplicationManager applicationManager,
        IOpenIddictScopeRepository openIddictScopeRepository,
        IOpenIddictScopeManager scopeManager)
        : base(configuration, openIddictApplicationRepository, applicationManager, openIddictScopeRepository, scopeManager)
    {
        _applicationManager = applicationManager;
    }

    protected override async Task CreateOrUpdateApplicationAsync(
        string applicationType,
        string name,
        string type,
        string consentType,
        string displayName,
        string? secret,
        List<string> grantTypes,
        List<string> scopes,
        List<string>? redirectUris = null,
        List<string>? postLogoutRedirectUris = null,
        string? clientUri = null,
        string? logoUri = null)
    {
        var application = await _applicationManager.FindByClientIdAsync(name);
        if (application is null)
        {
            await base.CreateOrUpdateApplicationAsync(applicationType, name, type, consentType, displayName,
                secret, grantTypes, scopes, redirectUris, postLogoutRedirectUris, clientUri, logoUri);
            application = await _applicationManager.FindByClientIdAsync(name);
        }
        else
        {
            var permissions = await _applicationManager.GetPermissionsAsync(application);
            var same =
                (await _applicationManager.GetClientTypeAsync(application)) == type
                && (await _applicationManager.GetConsentTypeAsync(application)) == consentType
                && (await _applicationManager.GetDisplayNameAsync(application)) == displayName
                && (await _applicationManager.GetClientUriAsync(application)) == clientUri
                && (await _applicationManager.GetLogoUriAsync(application)) == logoUri
                && SameSet(permissions.Where(p => p.StartsWith("gt:", StringComparison.Ordinal)), grantTypes.Select(g => "gt:" + g))
                && SameSet(permissions.Where(p => p.StartsWith(OpenIddictConstants.Permissions.Prefixes.Scope, StringComparison.Ordinal)), scopes.Select(s2 => OpenIddictConstants.Permissions.Prefixes.Scope + s2))
                && SameUriSet(await _applicationManager.GetRedirectUrisAsync(application), redirectUris ?? [])
                && SameUriSet(await _applicationManager.GetPostLogoutRedirectUrisAsync(application), postLogoutRedirectUris ?? []);
            if (!same)
            {
                await base.CreateOrUpdateApplicationAsync(applicationType, name, type, consentType, displayName,
                    secret, grantTypes, scopes, redirectUris, postLogoutRedirectUris, clientUri, logoUri);
                application = await _applicationManager.FindByClientIdAsync(name);
            }
        }

        if (application is not null &&
            type == OpenIddictConstants.ClientTypes.Public &&
            grantTypes.Contains(OpenIddictConstants.GrantTypes.AuthorizationCode))
        {
            await EnsurePkceRequirementAsync(application);
        }
    }

    private static bool SameSet(IEnumerable<string> current, IEnumerable<string> target) =>
        new HashSet<string>(current).SetEquals(target);

    private static bool SameUriSet(IEnumerable<string> current, IEnumerable<string?> target) =>
        new HashSet<Uri?>(current.Select(u => ParseUri(u))).SetEquals(target.Select(u => ParseUri(u!)));

    private static Uri? ParseUri(string raw) =>
        Uri.TryCreate((raw ?? "").Trim(), UriKind.Absolute, out var uri)
        && (!uri.IsFile || (raw ?? "").Trim().StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            ? uri
            : null;

    [UnitOfWork]
    public virtual async Task SeedAsync(DataSeedContext context)
    {
        await CreateScopesAsync();
        await CreateApplicationsAsync();
    }

    private async Task CreateScopesAsync()
    {
        await CreateScopesAsync(new OpenIddictScopeDescriptor
        {
            Name = "AbpAdmin",
            DisplayName = "AbpAdmin API",
            Resources = { "AbpAdmin" }
        });
    }

    private static string GetRequiredRootUrl(IConfiguration configuration, string clientSectionName)
    {
        var rootUrl = configuration[clientSectionName + ":RootUrl"]?.TrimEnd('/');
        if (rootUrl.IsNullOrWhiteSpace())
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.SeedRootUrlMissing)
                .WithData("client", clientSectionName);
        }

        return rootUrl!;
    }

    private async Task EnsurePkceRequirementAsync(object application)
    {
        var requirements = await _applicationManager.GetRequirementsAsync(application);
        if (requirements.Contains(OpenIddictConstants.Requirements.Features.ProofKeyForCodeExchange))
        {
            return;
        }

        var descriptor = new OpenIddictApplicationDescriptor();
        await _applicationManager.PopulateAsync(descriptor, application);
        descriptor.Requirements.Add(OpenIddictConstants.Requirements.Features.ProofKeyForCodeExchange);
        await _applicationManager.UpdateAsync(application, descriptor);
    }

    private async Task EnsureRedirectUrisAsync(
        string clientId,
        IReadOnlyList<string> redirectUris,
        IReadOnlyList<string> postLogoutRedirectUris)
    {
        var application = await _applicationManager.FindByClientIdAsync(clientId);
        if (application is null)
        {
            return;
        }

        var redirectTargets = ParseUris(clientId, redirectUris, "redirectUri");
        var postLogoutTargets = ParseUris(clientId, postLogoutRedirectUris, "postLogoutRedirectUri");

        var descriptor = new OpenIddictApplicationDescriptor();
        await _applicationManager.PopulateAsync(descriptor, application);

        if (SameUris(descriptor.RedirectUris, redirectTargets) && SameUris(descriptor.PostLogoutRedirectUris, postLogoutTargets))
        {
            return;
        }

        descriptor.RedirectUris.Clear();
        foreach (var uri in redirectTargets)
        {
            descriptor.RedirectUris.Add(uri);
        }

        descriptor.PostLogoutRedirectUris.Clear();
        foreach (var uri in postLogoutTargets)
        {
            descriptor.PostLogoutRedirectUris.Add(uri);
        }

        await _applicationManager.UpdateAsync(application, descriptor);
    }

    private static List<Uri> ParseUris(string clientId, IReadOnlyList<string> raws, string field)
    {
        var result = new List<Uri>();
        foreach (var raw in raws)
        {
            if (raw.IsNullOrWhiteSpace())
            {
                continue;
            }

            if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) || !uri.IsWellFormedOriginalString())
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.SeedRootUrlMissing)
                    .WithData("client", clientId)
                    .WithData(field, raw);
            }

            result.Add(uri);
        }

        return result;
    }

    private static bool SameUris(IEnumerable<Uri> current, IReadOnlyList<Uri> target) =>
        new HashSet<Uri>(current).SetEquals(target);

    private async Task CreateApplicationsAsync()
    {
        var commonScopes = new List<string> {
            OpenIddictConstants.Permissions.Scopes.Address,
            OpenIddictConstants.Permissions.Scopes.Email,
            OpenIddictConstants.Permissions.Scopes.Phone,
            OpenIddictConstants.Permissions.Scopes.Profile,
            OpenIddictConstants.Permissions.Scopes.Roles,
            "AbpAdmin"
        };

        var configurationSection = Configuration.GetSection("OpenIddict:Applications");

        var appClientId = configurationSection["AbpAdmin_App:ClientId"];
        if (!appClientId.IsNullOrWhiteSpace())
        {
            var appClientRootUrl = GetRequiredRootUrl(configurationSection, "AbpAdmin_App");
            var redirectUris = new List<string>
            {
                appClientRootUrl,
                $"{appClientRootUrl}/callback",
                $"{appClientRootUrl}/user/callback",
                $"{appClientRootUrl}/silent-renew"
            };
            redirectUris.AddRange(configurationSection
                .GetSection("AbpAdmin_App:ExtraRedirectUris").Get<List<string>>() ?? new List<string>());

            var postLogoutRedirectUris = new List<string>
            {
                appClientRootUrl,
                $"{appClientRootUrl}/",
                $"{appClientRootUrl}/user/login"
            };
            postLogoutRedirectUris.AddRange(configurationSection
                .GetSection("AbpAdmin_App:ExtraPostLogoutRedirectUris").Get<List<string>>() ?? new List<string>());

            await CreateOrUpdateApplicationAsync(
                applicationType: OpenIddictConstants.ApplicationTypes.Web,
                name: appClientId!,
                type: OpenIddictConstants.ClientTypes.Public,
                consentType: OpenIddictConstants.ConsentTypes.Implicit,
                displayName: "Ant Design Pro SPA",
                secret: null,
                grantTypes: new List<string> {
                    OpenIddictConstants.GrantTypes.AuthorizationCode,
                    OpenIddictConstants.GrantTypes.RefreshToken,
                    AbpAdminOpenIddictDefaults.GrantTypes.Passwordless,
                    AbpAdminOpenIddictDefaults.GrantTypes.Impersonation,
                    AbpAdminOpenIddictDefaults.GrantTypes.LinkedAccount
                },
                scopes: commonScopes,
                redirectUris: redirectUris,
                postLogoutRedirectUris: postLogoutRedirectUris,
                clientUri: appClientRootUrl,
                logoUri: "/images/clients/angular.svg"
            );

            await EnsureRedirectUrisAsync(appClientId!, redirectUris, postLogoutRedirectUris);
        }

        var swaggerClientId = configurationSection["AbpAdmin_Swagger:ClientId"];
        if (!swaggerClientId.IsNullOrWhiteSpace())
        {
            var swaggerRootUrl = GetRequiredRootUrl(configurationSection, "AbpAdmin_Swagger");

            await CreateOrUpdateApplicationAsync(
                applicationType: OpenIddictConstants.ApplicationTypes.Web,
                name: swaggerClientId!,
                type: OpenIddictConstants.ClientTypes.Public,
                consentType: OpenIddictConstants.ConsentTypes.Implicit,
                displayName: "Swagger Application",
                secret: null,
                grantTypes: new List<string> { OpenIddictConstants.GrantTypes.AuthorizationCode, },
                scopes: commonScopes,
                redirectUris: new List<string> { $"{swaggerRootUrl}/swagger/oauth2-redirect.html" },
                clientUri: swaggerRootUrl.EnsureEndsWith('/') + "swagger",
                logoUri: "/images/clients/swagger.svg"
            );
        }

        var testCliClientId = configurationSection["AbpAdmin_TestCli:ClientId"];
        var testCliSecret = configurationSection["AbpAdmin_TestCli:ClientSecret"];
        if (!testCliClientId.IsNullOrWhiteSpace() && !testCliSecret.IsNullOrWhiteSpace())
        {
            await CreateOrUpdateApplicationAsync(
                applicationType: OpenIddictConstants.ApplicationTypes.Native,
                name: testCliClientId!,
                type: OpenIddictConstants.ClientTypes.Confidential,
                consentType: OpenIddictConstants.ConsentTypes.Implicit,
                displayName: "Scripted Test Client (ROPC, confidential)",
                secret: testCliSecret,
                grantTypes: new List<string>
                {
                    OpenIddictConstants.GrantTypes.Password,
                    OpenIddictConstants.GrantTypes.RefreshToken
                },
                scopes: commonScopes,
                redirectUris: new List<string>(),
                postLogoutRedirectUris: new List<string>()
            );
        }
    }
}
