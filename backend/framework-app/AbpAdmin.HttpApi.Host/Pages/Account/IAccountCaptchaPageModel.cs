using System.Threading.Tasks;

namespace AbpAdmin.Pages.Account;

public interface IAccountCaptchaPageModel
{
    string? CaptchaProvider { get; set; }

    string? CaptchaSiteKey { get; set; }
}

public static class AccountCaptchaPageModelExtensions
{
    public static async Task LoadCaptchaAsync(
        this IAccountCaptchaPageModel model,
        AbpAdmin.Captcha.LoginCaptchaManager captchaManager,
        Volo.Abp.Settings.ISettingProvider settingProvider)
    {
        model.CaptchaProvider = await captchaManager.GetProviderAsync();
        model.CaptchaSiteKey = await settingProvider.GetOrNullAsync(
            AbpAdmin.Settings.AbpAdminSettings.Account.CaptchaSiteKey);
    }
}
