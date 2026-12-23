using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Localization;
using AbpAdmin.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Volo.Abp.Account.Web.Pages.Account;
using Volo.Abp.Emailing;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace AbpAdmin.Pages.Account;

public class TwoFactorVerificationModel : AccountPageModel
{
    [HiddenInput]
    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    [HiddenInput]
    [BindProperty(SupportsGet = true)]
    public string? ReturnUrlHash { get; set; }

    [HiddenInput]
    [BindProperty(SupportsGet = true)]
    public bool RememberMe { get; set; }

    [BindProperty]
    public bool RememberBrowser { get; set; }

    [BindProperty]
    [Required]
    public string? Code { get; set; }

    [BindProperty]
    public string? RecoveryCode { get; set; }

    [BindProperty]
    public string Provider { get; set; } = "Email";

    public List<string> Providers { get; private set; } = new();

    public bool CodeSent { get; set; }

    public bool IsAuthenticator => Provider == TokenOptions.DefaultAuthenticatorProvider;

    private readonly IOperationRateLimitingChecker _rateLimitingChecker;
    private readonly IEmailSender _emailSender;
    private readonly IStringLocalizer<AbpAdminResource> _abpAdminLocalizer;
    private readonly Volo.Abp.Sms.ISmsSender _smsSender;
    private readonly AbpAdmin.Sms.VerificationCodeSmsMessageFactory _smsMessageFactory;

    public TwoFactorVerificationModel(
        IOperationRateLimitingChecker rateLimitingChecker,
        IEmailSender emailSender,
        IStringLocalizer<AbpAdminResource> abpAdminLocalizer,
        Volo.Abp.Sms.ISmsSender smsSender,
        AbpAdmin.Sms.VerificationCodeSmsMessageFactory smsMessageFactory)
    {
        _rateLimitingChecker = rateLimitingChecker;
        _emailSender = emailSender;
        _abpAdminLocalizer = abpAdminLocalizer;
        _smsSender = smsSender;
        _smsMessageFactory = smsMessageFactory;
    }

    public virtual async Task<IActionResult> OnGetAsync()
    {
        var user = await SignInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            return RedirectToLogin();
        }

        await LoadProvidersAsync(user);
        return Page();
    }

    public virtual async Task<IActionResult> OnPostSendCodeAsync()
    {
        var user = await SignInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            return RedirectToLogin();
        }

        await LoadProvidersAsync(user);
        if (IsAuthenticator)
        {
            return Page();
        }

        await _rateLimitingChecker.CheckAsync(OperationRateLimitingPolicyNames.TwoFactorCode, user.Id.ToString());

        var code = await UserManager.GenerateTwoFactorTokenAsync(user, Provider);
        if (Provider == "Email")
        {
            await _emailSender.SendAsync(
                user.Email!,
                _abpAdminLocalizer["TwoFactorCodeSubject"],
                _abpAdminLocalizer["TwoFactorCodeBody", code]);
        }
        else
        {
            await _smsSender.SendAsync(await _smsMessageFactory.BuildAsync(user.PhoneNumber!, code));
        }

        await _rateLimitingChecker.ResetAsync(OperationRateLimitingPolicyNames.TwoFactorCodeVerify, user.Id.ToString());

        CodeSent = true;
        Alerts.Info(_abpAdminLocalizer["TwoFactorCodeSent"], null, true);
        return Page();
    }

    public virtual async Task<IActionResult> OnPostVerifyAsync()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        return await VerifyAsync(useRecoveryCode: false);
    }

    public virtual async Task<IActionResult> OnPostVerifyWithRecoveryCodeAsync()
    {
        if (string.IsNullOrWhiteSpace(RecoveryCode))
        {
            Alerts.Warning(_abpAdminLocalizer[AbpAdminDomainErrorCodes.Account.InvalidRecoveryCode], null, true);
            return Page();
        }

        return await VerifyAsync(useRecoveryCode: true);
    }

    private async Task<IActionResult> VerifyAsync(bool useRecoveryCode)
    {
        var user = await SignInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            return RedirectToLogin();
        }

        await LoadProvidersAsync(user);
        await _rateLimitingChecker.CheckAsync(OperationRateLimitingPolicyNames.TwoFactorCodeVerify, user.Id.ToString());

        var result = useRecoveryCode
            ? await SignInManager.TwoFactorRecoveryCodeSignInAsync(RecoveryCode!)
            : await SignInManager.TwoFactorSignInAsync(Provider, Code!, RememberMe, rememberClient: RememberBrowser);
        if (!result.Succeeded)
        {
            var error = useRecoveryCode
                ? AbpAdminDomainErrorCodes.Account.InvalidRecoveryCode
                : AbpAdminDomainErrorCodes.Account.InvalidTwoFactorCode;
            Alerts.Warning(_abpAdminLocalizer[error], null, true);
            return Page();
        }

        await _rateLimitingChecker.ResetAsync(OperationRateLimitingPolicyNames.TwoFactorCodeVerify, user.Id.ToString());
        (ReturnUrl, ReturnUrlHash) = ReturnUrlAuthorityGuard.Sanitize(ReturnUrl, ReturnUrlHash);
        return await RedirectSafelyAsync(ReturnUrl ?? "~/", ReturnUrlHash);
    }

    private async Task LoadProvidersAsync(IdentityUser user)
    {
        var valid = (await UserManager.GetValidTwoFactorProvidersAsync(user)).ToList();
        Providers = valid;
        if (!valid.Contains(Provider))
        {
            Provider = valid.Contains(TokenOptions.DefaultAuthenticatorProvider)
                ? TokenOptions.DefaultAuthenticatorProvider
                : valid.Contains("Email")
                    ? "Email"
                    : valid.FirstOrDefault() ?? "Email";
        }
    }

    private IActionResult RedirectToLogin()
    {
        return RedirectToPage("./Login", new { ReturnUrl, ReturnUrlHash });
    }
}
