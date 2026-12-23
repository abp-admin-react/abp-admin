using System;
using System.Threading.Tasks;
using AbpAdmin.Captcha;
using AbpAdmin.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Volo.Abp;
using Volo.Abp.Account.Web.Pages.Account;
using Volo.Abp.Settings;

namespace AbpAdmin.Pages.Account;

public class AbpAdminForgotPasswordModel : ForgotPasswordModel, IAccountCaptchaPageModel
{
    [BindProperty(Name = TurnstileCaptchaValidator.FormFieldName)]
    public string? TurnstileToken { get; set; }

    [BindProperty]
    public Guid? CaptchaId { get; set; }

    [BindProperty]
    public string? CaptchaCode { get; set; }

    public string? CaptchaProvider { get; set; }

    public string? CaptchaSiteKey { get; set; }

    private readonly LoginCaptchaManager _captchaManager;
    private readonly IStringLocalizer<AbpAdminResource> _abpAdminLocalizer;
    private readonly ISettingProvider _settingProvider;

    public AbpAdminForgotPasswordModel(
        LoginCaptchaManager captchaManager,
        IStringLocalizer<AbpAdminResource> abpAdminLocalizer,
        ISettingProvider settingProvider)
    {
        _captchaManager = captchaManager;
        _abpAdminLocalizer = abpAdminLocalizer;
        _settingProvider = settingProvider;
    }

    public override async Task<IActionResult> OnGetAsync()
    {
        await this.LoadCaptchaAsync(_captchaManager, _settingProvider);
        return await base.OnGetAsync();
    }

    public override async Task<IActionResult> OnPostAsync()
    {
        await this.LoadCaptchaAsync(_captchaManager, _settingProvider);

        try
        {
            await _captchaManager.ValidateAsync(TurnstileToken, CaptchaId, CaptchaCode);
        }
        catch (BusinessException ex)
        {
            Alerts.Danger(_abpAdminLocalizer[ex.Code ?? AbpAdminDomainErrorCodes.Account.CaptchaFailed]);
            return Page();
        }

        return await base.OnPostAsync();
    }
}
