using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Account;
using HttpAgent;

namespace AbpAdmin.OpenIddict;

[HttpClientName(AbpAdminApplicationModule.AuthServerTokenExchangeHttpClient)]
public interface IConnectTokenApi : IHttpDeclarative
{
    [Post("connect/token")]
    Task<HttpRemoteResult<ConnectTokenEndpointResponse>> ExchangeAsync(
        [FormUrlEncodedBody] Dictionary<string, string> form,
        [Header(AliasAs = "Authorization")] string? authorization = null,
        [Header(AliasAs = "__tenant")] string? tenantId = null,
        CancellationToken cancellationToken = default);
}

public sealed class ConnectTokenEndpointResponse
{
    [JsonPropertyName("access_token")]
    public string? AccessToken { get; set; }

    [JsonPropertyName("token_type")]
    public string? TokenType { get; set; }

    [JsonPropertyName("expires_in")]
    public int? ExpiresIn { get; set; }

    [JsonPropertyName("scope")]
    public string? Scope { get; set; }

    [JsonPropertyName("refresh_token")]
    public string? RefreshToken { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }

    [JsonPropertyName("error_description")]
    public string? ErrorDescription { get; set; }
}

internal static class ConnectTokenApiExtensions
{
    public static ImpersonationResultDto? ToImpersonationResult(this ConnectTokenEndpointResponse? payload)
    {
        if (payload is null || string.IsNullOrWhiteSpace(payload.AccessToken))
        {
            return null;
        }

        return new ImpersonationResultDto
        {
            AccessToken = payload.AccessToken,
            TokenType = string.IsNullOrWhiteSpace(payload.TokenType) ? "Bearer" : payload.TokenType,
            ExpiresIn = payload.ExpiresIn ?? 0,
            RefreshToken = payload.RefreshToken
        };
    }

    public static string? ReadOAuthError(this ConnectTokenEndpointResponse? response)
    {
        if (response == null)
        {
            return null;
        }

        string? reason;
        if (response.Error.IsNullOrWhiteSpace())
        {
            reason = response.ErrorDescription.IsNullOrWhiteSpace() ? null : response.ErrorDescription;
        }
        else
        {
            reason = response.ErrorDescription.IsNullOrWhiteSpace()
                ? response.Error
                : $"{response.Error}: {response.ErrorDescription}";
        }

        return reason is { Length: > 200 } ? reason[..200] : reason;
    }
}
