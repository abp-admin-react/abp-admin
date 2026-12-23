using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using OpenIddict.Abstractions;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.OpenIddict.Applications;
using Volo.Abp;

namespace AbpAdmin.OpenIddict;

[Authorize(AbpAdminPermissions.OpenIddict.Applications.Default)]
public class OpenIddictApplicationAppService : AbpAdminAppService, IOpenIddictApplicationAppService
{
    private readonly IOpenIddictApplicationRepository _applicationRepository;
    private readonly IAbpApplicationManager _applicationManager;
    private readonly IOpenIddictTokenExchanger _tokenExchanger;

    public OpenIddictApplicationAppService(
        IOpenIddictApplicationRepository applicationRepository,
        IAbpApplicationManager applicationManager,
        IOpenIddictTokenExchanger tokenExchanger)
    {
        _applicationRepository = applicationRepository;
        _applicationManager = applicationManager;
        _tokenExchanger = tokenExchanger;
    }

    public virtual async Task<PagedResultDto<OpenIddictApplicationDto>> QueryAsync(GridQueryInput input)
    {
        var query = await LazyServiceProvider.LazyGetRequiredService<IReadOnlyRepository<OpenIddictApplication, Guid>>().GetQueryableAsync();
        var grid = new GridQueryDefinition<OpenIddictApplication>()
            .SearchableField("clientId", x => x.ClientId)
            .SearchableField("displayName", x => x.DisplayName)
            .SearchableField("clientType", x => x.ClientType)
            .SearchableField("consentType", x => x.ConsentType);
        var page = await grid.ReadPageAsync(query, input, AsyncExecuter, "clientId", false, x => x.Id, Map);
        return new(page.TotalCount, page.Items);
    }

    public virtual async Task<PagedResultDto<OpenIddictApplicationDto>> GetListAsync(
        PagedAndSortedResultRequestDto input)
    {
        var count = await _applicationRepository.GetCountAsync();
        var items = await _applicationRepository.GetListAsync(
            input.Sorting,
            input.SkipCount,
            input.MaxResultCount);
        return new PagedResultDto<OpenIddictApplicationDto>(count, items.Select(Map).ToList());
    }

    public virtual async Task<OpenIddictApplicationDto> GetAsync(Guid id)
    {
        return Map(await _applicationRepository.GetAsync(id));
    }

    [Authorize(AbpAdminPermissions.OpenIddict.Applications.Create)]
    [Authorize(AbpAdminPermissions.OpenIddict.Applications.ManagePermissions)]
    public virtual async Task<OpenIddictApplicationDto> CreateAsync(CreateOpenIddictApplicationDto input)
    {
        var descriptor = OpenIddictApplicationDescriptorBuilder.Build(input);
        await _applicationManager.CreateAsync(descriptor);
        var entity = await _applicationRepository.FindByClientIdAsync(input.ClientId)
            ?? throw new EntityNotFoundException(typeof(OpenIddictApplication), input.ClientId);
        return Map(entity);
    }

    [Authorize(AbpAdminPermissions.OpenIddict.Applications.Update)]
    [Authorize(AbpAdminPermissions.OpenIddict.Applications.ManagePermissions)]
    public virtual async Task<OpenIddictApplicationDto> UpdateAsync(Guid id, UpdateOpenIddictApplicationDto input)
    {
        var application = await FindApplicationModelAsync(id);
        var descriptor = new AbpApplicationDescriptor();
        await _applicationManager.PopulateAsync(descriptor, application);
        OpenIddictApplicationDescriptorBuilder.Apply(descriptor, input);
        await _applicationManager.UpdateAsync(application, descriptor);
        return Map(await _applicationRepository.GetAsync(id));
    }

    [Authorize(AbpAdminPermissions.OpenIddict.Applications.Delete)]
    public virtual async Task DeleteAsync(Guid id)
    {
        var application = await FindApplicationModelAsync(id);
        await _applicationManager.DeleteAsync(application);
    }

    public virtual async Task<OpenIddictApplicationTokenLifetimeDto> GetTokenLifetimeAsync(Guid id)
    {
        var application = await FindApplicationModelAsync(id);
        var settings = await _applicationManager.GetSettingsAsync(application);
        return OpenIddictApplicationDescriptorBuilder.ToTokenLifetimeDto(settings);
    }

    [Authorize(AbpAdminPermissions.OpenIddict.Applications.Update)]
    public virtual async Task<OpenIddictApplicationTokenLifetimeDto> UpdateTokenLifetimeAsync(
        Guid id, UpdateOpenIddictApplicationTokenLifetimeDto input)
    {
        var application = await FindApplicationModelAsync(id);
        var descriptor = new AbpApplicationDescriptor();
        await _applicationManager.PopulateAsync(descriptor, application);
        OpenIddictApplicationDescriptorBuilder.ApplyTokenLifetimes(descriptor, input);
        await _applicationManager.UpdateAsync(application, descriptor);

        var settings = await _applicationManager.GetSettingsAsync(application);
        return OpenIddictApplicationDescriptorBuilder.ToTokenLifetimeDto(settings);
    }

    private async Task<object> FindApplicationModelAsync(Guid id)
    {
        var application = await _applicationManager.FindByIdAsync(id.ToString());
        if (application is null)
        {
            throw new EntityNotFoundException(typeof(OpenIddictApplication), id);
        }

        return application;
    }

    /// <summary>使用已登记客户端的凭据申请访问令牌。</summary>
    [Authorize(AbpAdminPermissions.OpenIddict.Applications.GenerateAccessToken)]
    public virtual async Task<GenerateAccessTokenResultDto> GenerateAccessTokenAsync(
        Guid id, GenerateAccessTokenInput input)
    {
        var entity = await _applicationRepository.GetAsync(id);
        var requestedScopes = (input.Scopes ?? Array.Empty<string>())
            .Where(x => !x.IsNullOrWhiteSpace())
            .Select(x => x.Trim())
            .Distinct()
            .ToArray();

        EnsureClientCredentialsAllowed(entity, OpenIddictTextUtils.ParseJsonArray(entity.Permissions), requestedScopes);

        return await _tokenExchanger.ExchangeAsync(entity.ClientId!, input.ClientSecret, requestedScopes);
    }

    private static void EnsureClientCredentialsAllowed(
        OpenIddictApplication entity, List<string> permissions, string[] requestedScopes)
    {
        if (!string.Equals(entity.ClientType, OpenIddictConstants.ClientTypes.Confidential,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.GenerateAccessTokenNotAllowed);
        }

        if (!permissions.Contains(OpenIddictConstants.Permissions.GrantTypes.ClientCredentials))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.GenerateAccessTokenNotAllowed);
        }

        var assignedScopes = GetAssignedScopes(permissions);
        foreach (var scope in requestedScopes)
        {
            if (!assignedScopes.Contains(scope))
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.ScopeNotAssigned)
                    .WithData("scope", scope);
            }
        }
    }

    private static List<string> GetAssignedScopes(List<string> permissions)
    {
        var scopePrefix = OpenIddictConstants.Permissions.Prefixes.Scope;
        return permissions
            .Where(x => x.StartsWith(scopePrefix, StringComparison.Ordinal))
            .Select(x => x[scopePrefix.Length..])
            .ToList();
    }

    private static OpenIddictApplicationDto Map(OpenIddictApplication item)
    {
        var permissions = OpenIddictTextUtils.ParseJsonArray(item.Permissions);
        var requirements = OpenIddictTextUtils.ParseJsonArray(item.Requirements);

        var allowAuthorizationCode =
            permissions.Contains(OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode);
        var allowImplicit =
            permissions.Contains(OpenIddictConstants.Permissions.GrantTypes.Implicit);

        var scopePrefix = OpenIddictConstants.Permissions.Prefixes.Scope;
        var grantTypePrefix = OpenIddictConstants.Permissions.Prefixes.GrantType;

        return new OpenIddictApplicationDto
        {
            Id = item.Id,
            ClientId = item.ClientId,
            DisplayName = item.DisplayName,
            ClientType = item.ClientType,
            ApplicationType = item.ApplicationType,
            ConsentType = item.ConsentType,
            ClientUri = item.ClientUri,
            LogoUri = item.LogoUri,
            RedirectUris = item.RedirectUris,
            PostLogoutRedirectUris = item.PostLogoutRedirectUris,
            FrontChannelLogoutUri = item.FrontChannelLogoutUri,
            AllowAuthorizationCodeFlow = allowAuthorizationCode,
            AllowImplicitFlow = allowImplicit,
            AllowHybridFlow = allowAuthorizationCode && allowImplicit &&
                (permissions.Contains(OpenIddictConstants.Permissions.ResponseTypes.CodeIdToken) ||
                 permissions.Contains(OpenIddictConstants.Permissions.ResponseTypes.CodeToken) ||
                 permissions.Contains(OpenIddictConstants.Permissions.ResponseTypes.CodeIdTokenToken)),
            AllowPasswordFlow =
                permissions.Contains(OpenIddictConstants.Permissions.GrantTypes.Password),
            AllowClientCredentialsFlow =
                permissions.Contains(OpenIddictConstants.Permissions.GrantTypes.ClientCredentials),
            AllowRefreshTokenFlow =
                permissions.Contains(OpenIddictConstants.Permissions.GrantTypes.RefreshToken),
            AllowTokenExchangeFlow =
                permissions.Contains(OpenIddictConstants.Permissions.GrantTypes.TokenExchange),
            AllowDeviceAuthorizationFlow =
                permissions.Contains(OpenIddictConstants.Permissions.GrantTypes.DeviceCode),
            EnableEndSessionEndpoint =
                permissions.Contains(OpenIddictConstants.Permissions.Endpoints.EndSession),
            EnablePushedAuthorizationEndpoint =
                permissions.Contains(OpenIddictConstants.Permissions.Endpoints.PushedAuthorization),
            RequirePkce =
                requirements.Contains(OpenIddictConstants.Requirements.Features.ProofKeyForCodeExchange),
            RequirePushedAuthorization =
                requirements.Contains(OpenIddictConstants.Requirements.Features.PushedAuthorizationRequests),
            Scopes = permissions
                .Where(x => x.StartsWith(scopePrefix, StringComparison.Ordinal))
                .Select(x => x[scopePrefix.Length..])
                .ToList(),
            ExtensionGrantTypes = permissions
                .Where(x => x.StartsWith(grantTypePrefix, StringComparison.Ordinal) &&
                    !OpenIddictApplicationDescriptorBuilder.StandardGrantTypePermissions.Contains(x))
                .Select(x => x[grantTypePrefix.Length..])
                .ToList()
        };
    }
}
