using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.OpenIddict;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Account;

public class ImpersonationTokenExchanger : ITransientDependency
{
    private readonly IConfiguration _configuration;
    private readonly IConnectTokenApi _connectTokenApi;

    public ImpersonationTokenExchanger(
        IConfiguration configuration,
        IConnectTokenApi connectTokenApi)
    {
        _configuration = configuration;
        _connectTokenApi = connectTokenApi;
    }

    public virtual async Task<ImpersonationResultDto> ExchangeAsync(
        string accessToken,
        IReadOnlyDictionary<string, string> extraParameters,
        string? clientId = null,
        CancellationToken cancellationToken = default)
    {
        if (accessToken.IsNullOrWhiteSpace())
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonationTokenExchangeFailed)
                .WithData("reason", "当前请求未携带访问令牌");
        }

        var authority = _configuration["AuthServer:Authority"];
        if (authority.IsNullOrWhiteSpace())
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonationTokenExchangeFailed)
                .WithData("reason", "AuthServer:Authority 未配置");
        }

        var form = new Dictionary<string, string>
        {
            ["grant_type"] = AbpAdminOpenIddictDefaults.GrantTypes.Impersonation,
            ["client_id"] = clientId ?? "AbpAdmin_App"
        };
        foreach (var (key, value) in extraParameters)
        {
            form[key] = value;
        }

        using var response = await _connectTokenApi.ExchangeAsync(
            form, authorization: $"Bearer {accessToken}", cancellationToken: cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonationTokenExchangeFailed)
                .WithData("reason", response.Result.ReadOAuthError() ?? $"HTTP {(int)response.StatusCode}");
        }

        return response.Result.ToImpersonationResult()
            ?? throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonationTokenExchangeFailed)
                .WithData("reason", "token 端点响应缺少 access_token");
    }
}
