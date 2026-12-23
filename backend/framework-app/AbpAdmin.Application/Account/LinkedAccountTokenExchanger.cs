using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.OpenIddict;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Account;

public class LinkedAccountTokenExchanger : ITransientDependency
{
    private readonly IConfiguration _configuration;
    private readonly IConnectTokenApi _connectTokenApi;

    public LinkedAccountTokenExchanger(
        IConfiguration configuration,
        IConnectTokenApi connectTokenApi)
    {
        _configuration = configuration;
        _connectTokenApi = connectTokenApi;
    }

    public virtual async Task<ImpersonationResultDto> ExchangeAsync(
        Guid targetUserId,
        string accessToken,
        string? clientId = null,
        Guid? tenantId = null,
        CancellationToken cancellationToken = default)
    {
        if (accessToken.IsNullOrWhiteSpace())
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.LinkedAccountSwitchFailed)
                .WithData("reason", "当前请求未携带访问令牌");
        }

        var authority = _configuration["AuthServer:Authority"];
        if (authority.IsNullOrWhiteSpace())
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.LinkedAccountSwitchFailed)
                .WithData("reason", "AuthServer:Authority 未配置");
        }

        var form = new Dictionary<string, string>
        {
            ["grant_type"] = AbpAdminOpenIddictDefaults.GrantTypes.LinkedAccount,
            ["client_id"] = clientId ?? "AbpAdmin_App",
            ["target_user_id"] = targetUserId.ToString()
        };

        using var response = await _connectTokenApi.ExchangeAsync(
            form,
            authorization: $"Bearer {accessToken}",
            tenantId: tenantId?.ToString(),
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.LinkedAccountSwitchFailed)
                .WithData("reason", response.Result.ReadOAuthError() ?? $"HTTP {(int)response.StatusCode}");
        }

        return response.Result.ToImpersonationResult()
            ?? throw new BusinessException(AbpAdminDomainErrorCodes.Account.LinkedAccountSwitchFailed)
                .WithData("reason", "token 端点响应缺少 access_token");
    }
}
