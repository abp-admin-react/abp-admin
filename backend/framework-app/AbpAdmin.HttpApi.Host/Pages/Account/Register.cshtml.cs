using System;
using System.Threading.Tasks;
using AbpAdmin.Captcha;
using AbpAdmin.Identity;
using AbpAdmin.Localization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Account;
using Volo.Abp.Account.Web;
using Volo.Abp.Account.Web.Pages.Account;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.Settings;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace AbpAdmin.Pages.Account;

/// <summary>
/// 注册表单采集公开昵称，登录名由服务端生成。验证码、外部账号关联与登录策略沿用既有流程。
/// </summary>
public class AbpAdminRegisterModel : RegisterModel, IAccountCaptchaPageModel
{
    [BindProperty]
    public string? Nickname { get; set; }

    [BindProperty(Name = TurnstileCaptchaValidator.FormFieldName)]
    public string? TurnstileToken { get; set; }

    /// <summary>图形验证码（Image provider）：图片标识与用户输入。</summary>
    [BindProperty]
    public Guid? CaptchaId { get; set; }

    [BindProperty]
    public string? CaptchaCode { get; set; }

    /// <summary>当前生效的验证码提供者：Turnstile | Image | null（未启用）。</summary>
    public string? CaptchaProvider { get; set; }

    public string? CaptchaSiteKey { get; set; }

    private readonly LoginCaptchaManager _captchaManager;
    private readonly IStringLocalizer<AbpAdminResource> _abpAdminLocalizer;
    private readonly ISettingProvider _settingProvider;

    public AbpAdminRegisterModel(
        IAccountAppService accountAppService,
        IAuthenticationSchemeProvider schemeProvider,
        IOptions<AbpAccountOptions> accountOptions,
        IdentityDynamicClaimsPrincipalContributorCache identityDynamicClaimsPrincipalContributorCache,
        LoginCaptchaManager captchaManager,
        IStringLocalizer<AbpAdminResource> abpAdminLocalizer,
        ISettingProvider settingProvider)
        : base(accountAppService, schemeProvider, accountOptions,
            identityDynamicClaimsPrincipalContributorCache)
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
        // POST 失败后会重新渲染页面，先恢复验证码配置供用户重试。
        await this.LoadCaptchaAsync(_captchaManager, _settingProvider);

        // 验证码通过后再创建账号。
        try
        {
            await _captchaManager.ValidateAsync(TurnstileToken, CaptchaId, CaptchaCode);
        }
        catch (BusinessException ex)
        {
            Alerts.Danger(_abpAdminLocalizer[ex.Code ?? AbpAdminDomainErrorCodes.Account.CaptchaFailed]);
            return Page();
        }

        if (!UserNickname.IsValid(Nickname))
        {
            ModelState.AddModelError(nameof(Nickname), _abpAdminLocalizer["Register:InvalidNickname", UserNickname.MaxLength]);
            return Page();
        }
        Nickname = Nickname!.Trim();

        // ABP 的注册模型要求 UserName；浏览器只提交昵称和邮箱。
        Input ??= new PostInput();
        Input.UserName = UserNickname.NewLoginName();
        ModelState.Remove($"{nameof(Input)}.{nameof(Input.UserName)}");
        return await base.OnPostAsync();
    }

    protected override async Task RegisterLocalUserAsync()
    {
        ValidateModel();
        var registration = new RegisterDto
        {
            AppName = "MVC",
            UserName = Input.UserName,
            EmailAddress = Input.EmailAddress,
            Password = Input.Password
        };
        registration.SetProperty(UserNickname.PropertyName, Nickname!);
        var account = await AccountAppService.RegisterAsync(registration);
        await SignInRegisteredUserAsync(await UserManager.GetByIdAsync(account.Id));
    }

    protected override async Task SignInRegisteredUserAsync(IdentityUser user, string? authenticationMethod = null)
    {
        // 外部提供方的注册路径直接使用 UserManager，不经过 RegisterDto。
        if (IsExternalLogin)
        {
            user.SetProperty(UserNickname.PropertyName, Nickname!);
            (await UserManager.UpdateAsync(user)).CheckErrors();
        }
        await base.SignInRegisteredUserAsync(user, authenticationMethod);
    }
}
