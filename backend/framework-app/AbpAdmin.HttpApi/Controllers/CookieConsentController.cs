using System;
using AbpAdmin.Gdpr;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Volo.Abp.AspNetCore.Mvc;

namespace AbpAdmin.Controllers;

/// <summary>记录用户对 Cookie 策略的选择。</summary>
[Route("api/app/cookie-consent")]
public class CookieConsentController : AbpController
{
    public const string ConsentCookieName = ".AbpAdmin.CookieConsent";

    private readonly AbpAdminCookieConsentOptions _options;

    public CookieConsentController(IOptions<AbpAdminCookieConsentOptions> options)
    {
        _options = options.Value;
    }

    /// <summary>
    /// 记录用户已接受 Cookie 策略。写入一个 cookie，Expiration 按配置。
    /// HttpOnly = false（前端要读），SameSite = Lax。
    /// </summary>
    [HttpPost("accept")]
    [AllowAnonymous]
    public IActionResult AcceptAsync()
    {
        Response.Cookies.Append(
            ConsentCookieName,
            "accepted",
            new CookieOptions
            {
                HttpOnly = false,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.Add(_options.Expiration),
                Path = "/"
            });

        return NoContent();
    }
}
