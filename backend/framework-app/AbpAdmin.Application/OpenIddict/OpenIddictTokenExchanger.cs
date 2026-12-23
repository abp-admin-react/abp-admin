using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Localization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using OpenIddict.Abstractions;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.OpenIddict;

public class OpenIddictTokenExchanger : IOpenIddictTokenExchanger, ITransientDependency
{
    private readonly IConnectTokenApi _connectTokenApi;
    private readonly IConfiguration _configuration;
    private readonly IStringLocalizer<AbpAdminResource> _localizer;

    public OpenIddictTokenExchanger(
        IConnectTokenApi connectTokenApi,
        IConfiguration configuration,
        IStringLocalizer<AbpAdminResource> localizer)
    {
        _connectTokenApi = connectTokenApi;
        _configuration = configuration;
        _localizer = localizer;
    }

    public virtual async Task<GenerateAccessTokenResultDto> ExchangeAsync(
        string clientId, string clientSecret, string[] scopes)
    {
        var authority = _configuration["AuthServer:Authority"];
        if (authority.IsNullOrWhiteSpace())
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.GenerateAccessTokenFailed)
                .WithData("reason", _localizer[AbpAdminDomainErrorCodes.Account.OpenIddictAuthorityNotConfigured].Value);
        }

        using var response = await _connectTokenApi.ExchangeAsync(new Dictionary<string, string>
        {
            ["grant_type"] = OpenIddictConstants.GrantTypes.ClientCredentials,
            ["client_id"] = clientId,
            ["client_secret"] = clientSecret,
            ["scope"] = string.Join(' ', scopes)
        });

        if (!response.IsSuccessStatusCode)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.GenerateAccessTokenFailed)
                .WithData("reason", response.Result.ReadOAuthError() ?? $"HTTP {(int)response.StatusCode}");
        }

        var payload = response.Result;
        if (payload?.AccessToken.IsNullOrWhiteSpace() != false)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.GenerateAccessTokenFailed)
                .WithData("reason", "token 端点响应缺少 access_token");
        }

        return new GenerateAccessTokenResultDto
        {
            AccessToken = payload.AccessToken!,
            TokenType = payload.TokenType.IsNullOrWhiteSpace() ? "Bearer" : payload.TokenType!,
            ExpiresInSeconds = payload.ExpiresIn ?? 0,
            GrantedScopes = payload.Scope?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>()
        };
    }
}
