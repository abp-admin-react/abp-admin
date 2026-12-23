using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Captcha;
using AbpAdmin.Localization;
using AbpAdmin.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Account.Settings;
using Volo.Abp.Account.Web;
using Volo.Abp.Account.Web.Pages.Account;
using Volo.Abp.Identity;
using Volo.Abp.OpenIddict;
using Volo.Abp.Settings;

namespace AbpAdmin.Pages.Account;

public class AbpAdminLoginModel : OpenIddictSupportedLoginModel, IAccountCaptchaPageModel
{
    [BindProperty(Name = TurnstileCaptchaValidator.FormFieldName)]
    public string? TurnstileToken { get; set; }

    [BindProperty]
    public Guid? CaptchaId { get; set; }

    [BindProperty]
    public string? CaptchaCode { get; set; }

    [BindProperty]
    public string? PasskeyCredentialJson { get; set; }

    public bool CaptchaEnabled { get; private set; }

    public string? CaptchaProvider { get; set; }

    public string? CaptchaSiteKey { get; set; }

    private readonly LoginCaptchaManager _captchaManager;
    private readonly IStringLocalizer<AbpAdminResource> _abpAdminLocalizer;
    private readonly IOperationRateLimitingChecker _rateLimitingChecker;

    public AbpAdminLoginModel(
        IAuthenticationSchemeProvider schemeProvider,
        IOptions<AbpAccountOptions> accountOptions,
        IOptions<IdentityOptions> identityOptions,
        IdentityDynamicClaimsPrincipalContributorCache identityDynamicClaimsPrincipalContributorCache,
        AbpOpenIddictRequestHelper openIddictRequestHelper,
        IWebHostEnvironment webHostEnvironment,
        LoginCaptchaManager captchaManager,
        IStringLocalizer<AbpAdminResource> abpAdminLocalizer,
        IOperationRateLimitingChecker rateLimitingChecker)
        : base(schemeProvider, accountOptions, identityOptions,
            identityDynamicClaimsPrincipalContributorCache, openIddictRequestHelper, webHostEnvironment)
    {
        _captchaManager = captchaManager;
        _abpAdminLocalizer = abpAdminLocalizer;
        _rateLimitingChecker = rateLimitingChecker;
    }

    protected override async Task ReplaceEmailToUsernameOfInputIfNeeds()
    {
        var original = LoginInput.UserNameOrEmailAddress;
        await base.ReplaceEmailToUsernameOfInputIfNeeds();
        if (!CurrentTenant.Id.HasValue && LoginInput.UserNameOrEmailAddress == Identity.EmployeeRegistry.PlatformLogin)
            LoginInput.UserNameOrEmailAddress = original;
    }

    public override async Task<IActionResult> OnGetAsync()
    {
        await LoadCaptchaAsync();
        return await base.OnGetAsync();
    }

    public override async Task<IActionResult> OnPostAsync(string action)
    {
        (ReturnUrl, ReturnUrlHash) = ReturnUrlAuthorityGuard.Sanitize(ReturnUrl, ReturnUrlHash);
        await LoadCaptchaAsync();
        if (action == "Login")
        {
            try
            {
                await _rateLimitingChecker.CheckAsync(
                    OperationRateLimitingPolicyNames.Login,
                    LoginInput?.UserNameOrEmailAddress);
            }
            catch (AbpAdminOperationRateLimitingException ex)
            {
                Alerts.Danger(_abpAdminLocalizer[ex.Code ?? AbpAdminDomainErrorCodes.RateLimiting.OperationRateLimitExceeded]);
                return await RedisplayLoginAsync();
            }

            try
            {
                await _captchaManager.ValidateAsync(TurnstileToken, CaptchaId, CaptchaCode);
            }
            catch (BusinessException ex)
            {
                Alerts.Danger(_abpAdminLocalizer[ex.Code ?? AbpAdminDomainErrorCodes.Account.CaptchaFailed]);
                return await RedisplayLoginAsync();
            }
        }

        return StripOneTimePromptFromRedirect(await base.OnPostAsync(action));
    }

    private static IActionResult StripOneTimePromptFromRedirect(IActionResult result)
    {
        if (result is not RedirectResult { Url: not null } redirect
            || !redirect.Url.Contains("/connect/authorize", StringComparison.Ordinal))
        {
            return result;
        }

        var stripped = StripPromptFromUrl(redirect.Url);
        return stripped == redirect.Url
            ? result
            : new RedirectResult(stripped, redirect.Permanent, redirect.PreserveMethod);
    }

    internal static string StripPromptFromUrl(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return url ?? string.Empty;
        }

        var parts = url.Split('?', 2);
        if (parts.Length < 2)
        {
            return url;
        }

        var strippedQuery = System.Text.RegularExpressions.Regex.Replace(
            parts[1],
            "(^|&)" + System.Text.RegularExpressions.Regex.Escape("prompt") + "=[^&]*",
            "$1",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (strippedQuery.StartsWith('&'))
        {
            strippedQuery = strippedQuery[1..];
        }

        strippedQuery = strippedQuery.Replace("&&", "&");
        if (strippedQuery.EndsWith('&'))
        {
            strippedQuery = strippedQuery[..^1];
        }

        return strippedQuery == parts[1]
            ? url
            : parts[0] + (strippedQuery.Length > 0 ? "?" + strippedQuery : string.Empty);
    }

    public virtual async Task<IActionResult> OnPostPasskeyAsync()
    {
        await LoadCaptchaAsync();
        try
        {
            await _captchaManager.ValidateAsync(TurnstileToken, CaptchaId, CaptchaCode);
        }
        catch (BusinessException ex)
        {
            Alerts.Danger(_abpAdminLocalizer[ex.Code ?? AbpAdminDomainErrorCodes.Account.CaptchaFailed]);
            return await RedisplayLoginAsync();
        }

        if (string.IsNullOrWhiteSpace(PasskeyCredentialJson))
        {
            Alerts.Danger(_abpAdminLocalizer[AbpAdminDomainErrorCodes.Account.PasskeyAssertionFailed]);
            return await RedisplayLoginAsync();
        }

        var result = await SignInManager.PasskeySignInAsync(PasskeyCredentialJson);
        if (!result.Succeeded)
        {
            Alerts.Danger(_abpAdminLocalizer[AbpAdminDomainErrorCodes.Account.PasskeyAssertionFailed]);
            return await RedisplayLoginAsync();
        }

        (ReturnUrl, ReturnUrlHash) = ReturnUrlAuthorityGuard.Sanitize(ReturnUrl, ReturnUrlHash);
        return StripOneTimePromptFromRedirect(await RedirectSafelyAsync(ReturnUrl ?? "~/", ReturnUrlHash));
    }

    protected override Task<IActionResult> TwoFactorLoginResultAsync()
    {
        var returnUrl = StripPromptFromUrl(ReturnUrl);
        return Task.FromResult<IActionResult>(RedirectToPage("./TwoFactorVerification", new
        {
            returnUrl,
            returnUrlHash = ReturnUrlHash,
            rememberMe = LoginInput.RememberMe
        }));
    }

    protected override async Task<List<LoginModel.ExternalProviderModel>> GetExternalProviders()
    {
        var providers = await base.GetExternalProviders();
        var visible = new List<LoginModel.ExternalProviderModel>();

        foreach (var provider in providers)
        {
            var enabled = await SettingProvider.GetOrNullAsync(
                $"AbpAdmin.Account.ExternalLogin.{provider.AuthenticationScheme}.Enabled");
            if (enabled?.Equals("true", StringComparison.OrdinalIgnoreCase) != true)
            {
                continue;
            }

            var clientId = await SettingProvider.GetOrNullAsync(
                $"AbpAdmin.Account.ExternalLogin.{provider.AuthenticationScheme}.ClientId");
            if (clientId.IsNullOrWhiteSpace())
            {
                continue;
            }

            visible.Add(provider);
        }

        return visible;
    }

    private async Task<IActionResult> RedisplayLoginAsync()
    {
        ExternalProviders = await GetExternalProviders();
        EnableLocalLogin = await SettingProvider.IsTrueAsync(AccountSettingNames.EnableLocalLogin);
        return Page();
    }

    private async Task LoadCaptchaAsync()
    {
        await this.LoadCaptchaAsync(_captchaManager, SettingProvider);
        CaptchaEnabled = CaptchaProvider != null;
    }
}
