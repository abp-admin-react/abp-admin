using System;
using System.Threading.Tasks;
using AbpAdmin.Settings;
using Volo.Abp;
using Volo.Abp.Domain.Services;
using Volo.Abp.Settings;

namespace AbpAdmin.Captcha;

public class LoginCaptchaManager : DomainService
{
    public const string ProviderTurnstile = "Turnstile";
    public const string ProviderImage = "Image";

    private readonly TurnstileCaptchaValidator _turnstileValidator;
    private readonly ImageCaptchaManager _imageCaptchaManager;
    private readonly ISettingProvider _settingProvider;

    public LoginCaptchaManager(
        TurnstileCaptchaValidator turnstileValidator,
        ImageCaptchaManager imageCaptchaManager,
        ISettingProvider settingProvider)
    {
        _turnstileValidator = turnstileValidator;
        _imageCaptchaManager = imageCaptchaManager;
        _settingProvider = settingProvider;
    }

    public virtual async Task<string?> GetProviderAsync()
    {
        if (!await _settingProvider.IsTrueAsync(AbpAdminSettings.Account.CaptchaEnabled))
        {
            return null;
        }

        var provider = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Account.CaptchaProvider);
        if (string.Equals(provider, ProviderImage, StringComparison.OrdinalIgnoreCase))
        {
            return ProviderImage;
        }

        var siteKey = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Account.CaptchaSiteKey);
        return string.IsNullOrWhiteSpace(siteKey) ? null : ProviderTurnstile;
    }

    public virtual async Task<bool> IsEnabledAsync()
    {
        return await GetProviderAsync() != null;
    }

    public virtual async Task ValidateAsync(string? turnstileToken, Guid? captchaId, string? captchaCode)
    {
        var provider = await GetProviderAsync();
        if (provider == null)
        {
            return;
        }

        if (provider == ProviderImage)
        {
            if (captchaId == null || string.IsNullOrWhiteSpace(captchaCode) ||
                !await _imageCaptchaManager.ValidateAndConsumeAsync(captchaId.Value, captchaCode))
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Account.CaptchaFailed);
            }

            return;
        }

        await _turnstileValidator.ValidateAsync(turnstileToken);
    }
}
