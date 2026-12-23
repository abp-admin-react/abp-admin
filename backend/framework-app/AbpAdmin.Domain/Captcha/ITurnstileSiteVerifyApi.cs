using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using HttpAgent;

namespace AbpAdmin.Captcha;

public static class TurnstileHttpClients
{
    public const string SiteVerify = "Turnstile";
}

[HttpClientName(TurnstileHttpClients.SiteVerify)]
public interface ITurnstileSiteVerifyApi : IHttpDeclarative
{
    [Post("https://challenges.cloudflare.com/turnstile/v0/siteverify")]
    Task<HttpRemoteResult<TurnstileVerifyResponse>> VerifyAsync(
        [FormUrlEncodedBody] Dictionary<string, string> form);
}

public sealed class TurnstileVerifyResponse
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("error-codes")]
    public string[]? ErrorCodes { get; set; }
}
