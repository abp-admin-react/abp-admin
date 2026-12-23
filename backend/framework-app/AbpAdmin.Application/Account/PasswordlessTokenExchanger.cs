using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.OpenIddict;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Account;

public class PasswordlessTokenExchanger : ITransientDependency
{
    private readonly IConfiguration _configuration;
    private readonly IConnectTokenApi _connectTokenApi;
    private readonly ILogger<PasswordlessTokenExchanger> _logger;

    public PasswordlessTokenExchanger(
        IConfiguration configuration,
        IConnectTokenApi connectTokenApi,
        ILogger<PasswordlessTokenExchanger> logger)
    {
        _configuration = configuration;
        _connectTokenApi = connectTokenApi;
        _logger = logger;
    }

    public virtual async Task<ImpersonationResultDto> ExchangeAsync(
        string email,
        string? code,
        string? magicLinkToken,
        Guid? tenantId,
        CancellationToken cancellationToken = default)
    {
        if (_configuration["AuthServer:Authority"].IsNullOrWhiteSpace())
        {
            _logger.LogWarning("passwordless 换票失败：AuthServer:Authority 未配置");
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidMagicLink);
        }

        var form = new Dictionary<string, string>
        {
            ["grant_type"] = AbpAdminOpenIddictDefaults.GrantTypes.Passwordless,
            ["client_id"] = _configuration["OpenIddict:Applications:AbpAdmin_App:ClientId"] ?? "AbpAdmin_App",
            ["email"] = email
        };
        if (!code.IsNullOrWhiteSpace())
        {
            form["code"] = code;
        }
        if (!magicLinkToken.IsNullOrWhiteSpace())
        {
            form["magic_link_token"] = magicLinkToken;
        }

        using var response = await _connectTokenApi.ExchangeAsync(
            form,
            authorization: null,
            tenantId: tenantId?.ToString(),
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "passwordless 换票失败：email={Email}, tenantId={TenantId}, reason={Reason}",
                email, tenantId, response.Result.ReadOAuthError() ?? $"HTTP {(int)response.StatusCode}");
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidMagicLink);
        }

        var result = response.Result.ToImpersonationResult();
        if (result == null)
        {
            _logger.LogWarning(
                "passwordless 换票失败：token 端点响应缺少 access_token, email={Email}", email);
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidMagicLink);
        }

        return result;
    }
}
