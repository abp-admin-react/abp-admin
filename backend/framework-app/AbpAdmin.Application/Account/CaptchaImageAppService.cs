using System;
using System.Threading.Tasks;
using AbpAdmin.Captcha;
using AbpAdmin.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Account;

/// <summary>匿名获取登录验证码图片。是否强制验码由登录端决定。</summary>
[AllowAnonymous]
public class CaptchaImageAppService : ApplicationService
{
    private readonly CaptchaImageGenerator _generator;
    private readonly ImageCaptchaManager _imageCaptchaManager;

    public CaptchaImageAppService(
        CaptchaImageGenerator generator,
        ImageCaptchaManager imageCaptchaManager)
    {
        _generator = generator;
        _imageCaptchaManager = imageCaptchaManager;
    }

    /// <summary>获取登录验证码的图片数据 URL。</summary>
    [OperationRateLimiting(OperationRateLimitingPolicyNames.CaptchaImage)]
    public virtual async Task<CaptchaImageDto> GetAsync()
    {
        var id = GuidGenerator.Create();
        var (code, png) = _generator.Generate();
        await _imageCaptchaManager.RememberAsync(id, code);

        return new CaptchaImageDto
        {
            Id = id,
            ImageDataUrl = $"data:image/png;base64,{Convert.ToBase64String(png)}"
        };
    }
}
