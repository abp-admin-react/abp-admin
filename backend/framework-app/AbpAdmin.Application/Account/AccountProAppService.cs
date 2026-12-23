using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Permissions;
using AbpAdmin.RateLimiting;
using AbpAdmin.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Account.Settings;
using Volo.Abp.Caching;
using Volo.Abp.Emailing;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;
using Volo.Abp.Users;

namespace AbpAdmin.Account;

public class AccountProAppService : AbpAdminAppService, IAccountProAppService
{
    private readonly IdentityUserManager _userManager;
    private readonly IIdentityUserRepository _userRepository;
    private readonly IEmailSender _emailSender;
    private readonly Volo.Abp.Sms.ISmsSender _smsSender;
    private readonly AbpAdmin.Sms.VerificationCodeSmsMessageFactory _smsMessageFactory;
    private readonly ISettingProvider _settingProvider;
    private readonly IOperationRateLimitingChecker _rateLimitingChecker;
    private readonly IDistributedCache<PasswordlessLoginTokenCacheItem> _passwordlessTokenCache;
    private readonly ImpersonationManager _impersonationManager;
    private readonly PasswordlessLoginManager _passwordlessLoginManager;
    private readonly ImpersonationTokenExchanger _tokenExchanger;
    private readonly PasswordlessTokenExchanger _passwordlessTokenExchanger;
    private readonly PasswordlessMagicLinkUrlBuilder _magicLinkUrlBuilder;
    private readonly ITenantStore _tenantStore;
    private readonly ITenantNormalizer _tenantNormalizer;
    private readonly IDistributedCache<EmailConfirmationCodeCacheItem> _emailConfirmationCodeCache;

    public ICurrentAccessTokenProvider AccessTokenProvider { get; set; } = new NullCurrentAccessTokenProvider();

    public AccountProAppService(
        IdentityUserManager userManager,
        IIdentityUserRepository userRepository,
        IEmailSender emailSender,
        Volo.Abp.Sms.ISmsSender smsSender,
        AbpAdmin.Sms.VerificationCodeSmsMessageFactory smsMessageFactory,
        ISettingProvider settingProvider,
        IOperationRateLimitingChecker rateLimitingChecker,
        IDistributedCache<PasswordlessLoginTokenCacheItem> passwordlessTokenCache,
        ImpersonationManager impersonationManager,
        PasswordlessLoginManager passwordlessLoginManager,
        ImpersonationTokenExchanger tokenExchanger,
        PasswordlessTokenExchanger passwordlessTokenExchanger,
        PasswordlessMagicLinkUrlBuilder magicLinkUrlBuilder,
        ITenantStore tenantStore,
        ITenantNormalizer tenantNormalizer,
        IDistributedCache<EmailConfirmationCodeCacheItem> emailConfirmationCodeCache)
    {
        _userManager = userManager;
        _userRepository = userRepository;
        _emailSender = emailSender;
        _smsSender = smsSender;
        _smsMessageFactory = smsMessageFactory;
        _settingProvider = settingProvider;
        _rateLimitingChecker = rateLimitingChecker;
        _passwordlessTokenCache = passwordlessTokenCache;
        _impersonationManager = impersonationManager;
        _passwordlessLoginManager = passwordlessLoginManager;
        _tokenExchanger = tokenExchanger;
        _passwordlessTokenExchanger = passwordlessTokenExchanger;
        _magicLinkUrlBuilder = magicLinkUrlBuilder;
        _tenantStore = tenantStore;
        _tenantNormalizer = tenantNormalizer;
        _emailConfirmationCodeCache = emailConfirmationCodeCache;
    }

    private async Task HandleUnknownEmailAsync(string email, string operation)
    {
        var preventEnumeration = await _settingProvider.IsTrueAsync(AbpAdminSettings.Account.PreventEmailEnumeration);
        if (!preventEnumeration)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.EmailNotRegistered);
        }

        await AccountAntiEnumeration.DelayAsync();
        Logger.LogWarning("{Operation}: 未知或锁定邮箱 {Email}，防枚举模式返回", operation, email);
    }

    [AllowAnonymous]
    public virtual async Task SendEmailConfirmationCodeAsync(SendEmailConfirmationCodeInput input)
    {
        var user = await _userRepository.FindByNormalizedEmailAsync(input.Email.ToUpperInvariant());
        var isValidUser = user != null && !await _userManager.IsLockedOutAsync(user);

        await _rateLimitingChecker.CheckAsync(OperationRateLimitingPolicyNames.EmailVerificationCode, input.Email);

        if (!isValidUser)
        {
            await HandleUnknownEmailAsync(input.Email, nameof(SendEmailConfirmationCodeAsync));
            return;
        }

        var code = System.Security.Cryptography.RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        var cacheKey = BuildEmailConfirmationCacheKey(input.Email);
        await _emailConfirmationCodeCache.RemoveAsync(cacheKey);
        await _emailConfirmationCodeCache.SetAsync(
            cacheKey,
            new EmailConfirmationCodeCacheItem
            {
                CodeHash = EmailConfirmationCodeCacheItem.Hash(code, CurrentTenant.Id, input.Email),
                ExpiresAt = Clock.Now.AddMinutes(10)
            },
            new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10)
            });

        await _emailSender.SendAsync(
            input.Email,
            L["EmailConfirmationCodeSubject"],
            L["EmailConfirmationCodeBody", code]
        );

        await _rateLimitingChecker.ResetAsync(OperationRateLimitingPolicyNames.EmailVerificationCodeVerify, input.Email);

        Logger.LogInformation("邮箱确认验证码已发送至 {Email}", input.Email);
    }

    [AllowAnonymous]
    public virtual async Task SendPhoneNumberConfirmationCodeAsync(SendPhoneNumberConfirmationCodeInput input)
    {
        var users = await _userRepository.GetListAsync(phoneNumber: input.PhoneNumber);
        var user = users.FirstOrDefault();
        var isValidUser = user != null && !await _userManager.IsLockedOutAsync(user);


        if (!isValidUser)
        {
            await AccountAntiEnumeration.DelayAsync();
            Logger.LogWarning("SendPhoneNumberConfirmationCodeAsync: 未知或锁定手机号 {PhoneNumber}，防枚举模式返回", input.PhoneNumber);
            return;
        }

        var code = await _userManager.GenerateChangePhoneNumberTokenAsync(user!, input.PhoneNumber);

        await _smsSender.SendAsync(await _smsMessageFactory.BuildAsync(input.PhoneNumber, code));

        await _rateLimitingChecker.ResetAsync(OperationRateLimitingPolicyNames.SmsVerificationCodeVerify, input.PhoneNumber);

        Logger.LogInformation("手机号确认验证码已发送，手机号 {PhoneNumber}", input.PhoneNumber);
    }

    [AllowAnonymous]
    public virtual async Task ConfirmEmailAsync(ConfirmEmailInput input)
    {
        await _rateLimitingChecker.CheckAsync(OperationRateLimitingPolicyNames.EmailVerificationCodeVerify, input.Email);

        var user = await _userRepository.FindByNormalizedEmailAsync(input.Email.ToUpperInvariant());
        if (user == null)
        {
            await AccountAntiEnumeration.DelayAsync();
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidEmailConfirmationCode);
        }

        var cacheKey = BuildEmailConfirmationCacheKey(input.Email);
        var cacheItem = await _emailConfirmationCodeCache.GetAsync(cacheKey);
        await _emailConfirmationCodeCache.RemoveAsync(cacheKey);
        if (cacheItem == null || !cacheItem.IsValid(CurrentTenant.Id, input.Email, input.Code, Clock.Now))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidEmailConfirmationCode);
        }

        user.SetEmailConfirmed(true);
        (await _userManager.UpdateAsync(user)).CheckErrors();

        await _rateLimitingChecker.ResetAsync(OperationRateLimitingPolicyNames.EmailVerificationCodeVerify, input.Email);

        Logger.LogInformation("邮箱 {Email} 确认成功", input.Email);
    }

    [AllowAnonymous]
    public virtual async Task ConfirmPhoneNumberAsync(ConfirmPhoneNumberInput input)
    {
        await _rateLimitingChecker.CheckAsync(OperationRateLimitingPolicyNames.SmsVerificationCodeVerify, input.PhoneNumber);

        var users = await _userRepository.GetListAsync(phoneNumber: input.PhoneNumber);
        var user = users.FirstOrDefault();
        if (user == null)
        {
            await AccountAntiEnumeration.DelayAsync();
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidPhoneConfirmationCode);
        }

        var result = await _userManager.VerifyChangePhoneNumberTokenAsync(user, input.Code, input.PhoneNumber);
        if (!result)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidPhoneConfirmationCode);
        }

        user.SetPhoneNumberConfirmed(true);
        await _userManager.UpdateAsync(user);

        await _rateLimitingChecker.ResetAsync(OperationRateLimitingPolicyNames.SmsVerificationCodeVerify, input.PhoneNumber);

        Logger.LogInformation("手机号 {PhoneNumber} 确认成功", input.PhoneNumber);
    }

    [AllowAnonymous]
    public virtual async Task SendPasswordlessLoginCodeAsync(SendPasswordlessLoginCodeInput input)
    {
        var mode = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Account.PasswordlessLoginMode)
                   ?? "OtpAndMagicLink";

        var user = await _userRepository.FindByNormalizedEmailAsync(input.Email.ToUpperInvariant());
        var isValidUser = user != null
                          && !await _userManager.IsLockedOutAsync(user)
                          && user.EmailConfirmed
                          && await LazyServiceProvider.LazyGetRequiredService<Identity.EmployeeRegistry>()
                              .CurrentVersionAsync(user.Id, user.TenantId) != null;

        await _rateLimitingChecker.CheckAsync(OperationRateLimitingPolicyNames.EmailVerificationCode, input.Email);

        if (!isValidUser)
        {
            if (user != null)
            {
                Logger.LogWarning(
                    "SendPasswordlessLoginCodeAsync: 邮箱 {Email} 未确认或已锁定，按防枚举口径静默返回", input.Email);
            }
            await HandleUnknownEmailAsync(input.Email, nameof(SendPasswordlessLoginCodeAsync));
            return;
        }

        var lifetimeSeconds = await GetClampedLifetimeSecondsAsync(
            AbpAdminSettings.Account.PasswordlessLoginTokenLifetimeSeconds,
            AbpAdminAccountConsts.PasswordlessTokenLifetimeDefaultSeconds,
            AbpAdminAccountConsts.PasswordlessTokenLifetimeMinSeconds,
            AbpAdminAccountConsts.PasswordlessTokenLifetimeMaxSeconds);

        var cacheKey = _passwordlessLoginManager.BuildCacheKey(CurrentTenant.Id, input.Email);
        var code = System.Security.Cryptography.RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        var magicLinkToken = Guid.NewGuid().ToString("N");

        var cacheItem = new PasswordlessLoginTokenCacheItem
        {
            Email = input.Email,
            Code = code,
            MagicLinkToken = magicLinkToken,
            ExpiresAt = Clock.Now.AddSeconds(lifetimeSeconds)
        };

        await _passwordlessTokenCache.RemoveAsync(cacheKey);
        await _passwordlessTokenCache.SetAsync(cacheKey, cacheItem, new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
        {
            AbsoluteExpiration = cacheItem.ExpiresAt
        });
        await _rateLimitingChecker.ResetAsync(OperationRateLimitingPolicyNames.EmailVerificationCodeVerify, input.Email);

        var sendOtp = mode is "OtpAndMagicLink" or "OtpOnly";
        var sendMagicLink = mode is "OtpAndMagicLink" or "MagicLinkOnly";

        if (sendOtp || sendMagicLink)
        {
            string? magicLinkUrl = null;
            if (sendMagicLink)
            {
                var tenantName = CurrentTenant.Id == null
                    ? null
                    : (await _tenantStore.FindAsync(CurrentTenant.Id.Value))?.Name;
                magicLinkUrl = _magicLinkUrlBuilder.BuildLoginUrl(magicLinkToken, input.Email, tenantName);
            }

            var body = BuildPasswordlessEmailBody(
                L["PasswordlessLoginBody"].Value, code, magicLinkUrl, sendOtp, sendMagicLink, lifetimeSeconds);
            await _emailSender.SendAsync(input.Email, L["PasswordlessLoginSubject"].Value, body);
        }

        Logger.LogInformation("无密码登录凭据已发送至 {Email}，模式：{Mode}", input.Email, mode);
    }

    /// <summary>使用一次性邮件链接或验证码登录，两种凭据只能提交一种。</summary>
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public virtual async Task<ImpersonationResultDto> LoginWithMagicLinkAsync(LoginWithMagicLinkInput input)
    {
        if (input.MagicLinkToken.IsNullOrWhiteSpace() && input.Code.IsNullOrWhiteSpace())
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidMagicLink);
        }

        Guid? tenantId = null;
        if (!input.TenantName.IsNullOrWhiteSpace())
        {
            var tenant = await _tenantStore.FindAsync(_tenantNormalizer.NormalizeName(input.TenantName)!);
            if (tenant == null || !tenant.IsActive)
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidMagicLink);
            }

            tenantId = tenant.Id;
        }

        using (CurrentTenant.Change(tenantId))
        {
            var cancellationToken = GetRequestAbortedOrNone();

            return await _passwordlessTokenExchanger.ExchangeAsync(
                input.Email, input.Code, input.MagicLinkToken, tenantId, cancellationToken);
        }
    }

    private string BuildEmailConfirmationCacheKey(string email)
    {
        return $"email-confirmation:{CurrentTenant.Id?.ToString() ?? "host"}:{email.ToUpperInvariant()}";
    }

    private async Task<int> GetClampedLifetimeSecondsAsync(string settingName, int defaultValue, int min, int max)
    {
        var raw = await _settingProvider.GetOrNullAsync(settingName);
        if (!string.IsNullOrWhiteSpace(raw) && int.TryParse(raw, out var parsed))
        {
            if (parsed < min || parsed > max)
            {
                Logger.LogWarning("{SettingName} 值 {Value} 超出范围 [{Min}, {Max}]，已钳制", settingName, parsed, min, max);
                return Math.Clamp(parsed, min, max);
            }

            return parsed;
        }

        return defaultValue;
    }

    private static string BuildPasswordlessEmailBody(
        string template,
        string code,
        string? magicLinkUrl,
        bool sendOtp,
        bool sendMagicLink,
        int lifetimeSeconds)
    {
        var body = template;

        body = sendOtp
            ? body.Replace("{Code}", code)
            : body.Replace("{Code}", string.Empty);

        body = body.Replace("{MagicLinkUrl}", sendMagicLink ? magicLinkUrl ?? string.Empty : string.Empty);
        body = body.Replace("{LifetimeSeconds}", lifetimeSeconds.ToString());

        return body;
    }

    [Authorize]
    public virtual async Task<TwoFactorStatusDto> GetTwoFactorStatusAsync()
    {
        var user = await _userManager.GetByIdAsync(CurrentUser.GetId());
        return new TwoFactorStatusDto
        {
            TwoFactorEnabled = user.TwoFactorEnabled,
            EmailConfirmed = user.EmailConfirmed,
            PhoneNumberConfirmed = user.PhoneNumberConfirmed
        };
    }

    [Authorize]
    public virtual async Task SetTwoFactorEnabledAsync(SetTwoFactorEnabledInput input)
    {
        var user = await _userManager.GetByIdAsync(CurrentUser.GetId());

        if (input.Enabled)
        {
            Identity.TwoFactorGuard.EnsureCanEnable(user);
        }

        if (!input.Enabled)
        {
            await VerifyTwoFactorCodeInternalAsync(user, input.Code, input.Provider);
        }

        var result = await _userManager.SetTwoFactorEnabledAsync(user, input.Enabled);
        if (!result.Succeeded)
        {
            throw new BusinessException("AbpAdmin:SetTwoFactorEnabledFailed")
                .WithData("Errors", string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        Logger.LogInformation("用户 {UserId} 双因素认证已{Action}", user.Id, input.Enabled ? "启用" : "禁用");
    }

    [Authorize]
    public virtual async Task SendTwoFactorCodeAsync(SendTwoFactorCodeInput input)
    {
        var user = await _userManager.GetByIdAsync(CurrentUser.GetId());
        var provider = input.Provider ?? (user.EmailConfirmed ? "Email" : user.PhoneNumberConfirmed ? "Phone" : null);

        if (provider == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.TwoFactorNoConfirmedProvider);
        }

        await _rateLimitingChecker.CheckAsync(OperationRateLimitingPolicyNames.TwoFactorCode, user.Id.ToString());

        string code;
        if (provider == "Email")
        {
            code = await _userManager.GenerateTwoFactorTokenAsync(user, "Email");
            await _emailSender.SendAsync(user.Email!, L["TwoFactorCodeSubject"], L["TwoFactorCodeBody", code]);
        }
        else
        {
            code = await _userManager.GenerateTwoFactorTokenAsync(user, "Phone");
            await _smsSender.SendAsync(await _smsMessageFactory.BuildAsync(user.PhoneNumber!, code));
        }

        await _rateLimitingChecker.ResetAsync(OperationRateLimitingPolicyNames.TwoFactorCodeVerify, user.Id.ToString());

        Logger.LogInformation("双因素验证码已发送，用户 {UserId}，通道 {Provider}", user.Id, provider);
    }

    [Authorize]
    public virtual async Task VerifyTwoFactorCodeAsync(VerifyTwoFactorCodeInput input)
    {
        var user = await _userManager.GetByIdAsync(CurrentUser.GetId());
        await VerifyTwoFactorCodeInternalAsync(user, input.Code, input.Provider);

        Logger.LogInformation("双因素验证通过，用户 {UserId}", user.Id);
    }

    private async Task VerifyTwoFactorCodeInternalAsync(
        Volo.Abp.Identity.IdentityUser user, string? code, string? provider)
    {
        var resolved = provider
                       ?? (user.EmailConfirmed ? "Email" : null)
                       ?? (user.PhoneNumberConfirmed ? "Phone" : null)
                       ?? ((await _userManager.GetValidTwoFactorProvidersAsync(user))
                           .Contains(TokenOptions.DefaultAuthenticatorProvider)
                               ? TokenOptions.DefaultAuthenticatorProvider
                               : null);

        if (resolved == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.TwoFactorNoConfirmedProvider);
        }

        if (code.IsNullOrWhiteSpace())
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidTwoFactorCode);
        }

        await _rateLimitingChecker.CheckAsync(OperationRateLimitingPolicyNames.TwoFactorCodeVerify, user.Id.ToString());

        var isValid = await _userManager.VerifyTwoFactorTokenAsync(user, resolved, code);
        if (!isValid)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidTwoFactorCode);
        }

        await _rateLimitingChecker.ResetAsync(OperationRateLimitingPolicyNames.TwoFactorCodeVerify, user.Id.ToString());
    }

    [Authorize(AbpAdminPermissions.Impersonation.Tenant)]
    public virtual Task<ImpersonationResultDto> ImpersonateTenantAsync(ImpersonateTenantInput input)
    {
        return ExchangeImpersonationTokenAsync(new Dictionary<string, string>
        {
            ["tenant_id"] = input.TenantId.ToString()
        });
    }

    [Authorize(AbpAdminPermissions.Impersonation.User)]
    public virtual Task<ImpersonationResultDto> ImpersonateUserAsync(ImpersonateUserInput input)
    {
        return ExchangeImpersonationTokenAsync(new Dictionary<string, string>
        {
            ["user_id"] = input.UserId.ToString()
        });
    }

    [Authorize]
    public virtual async Task<ImpersonationResultDto> BackToMyAccountAsync()
    {
        await _impersonationManager.GetImpersonatorUserOrThrowAsync();

        return await ExchangeImpersonationTokenAsync(new Dictionary<string, string>());
    }

    [Authorize]
    public virtual Task<ImpersonationResultDto> StartDelegationAsync(Guid delegationId)
    {
        return ExchangeImpersonationTokenAsync(new Dictionary<string, string>
        {
            ["delegation_id"] = delegationId.ToString()
        });
    }

    private async Task<ImpersonationResultDto> ExchangeImpersonationTokenAsync(Dictionary<string, string> extraParameters)
    {
        var cancellationToken = GetRequestAbortedOrNone();

        return await _tokenExchanger.ExchangeAsync(
            AccessTokenProvider.GetAccessToken()!,
            extraParameters,
            CurrentUser.FindClaimValue("client_id"),
            cancellationToken);
    }

    [AllowAnonymous]
    public virtual async Task<bool> IsSelfRegistrationEnabledAsync()
    {
        return await _settingProvider.IsTrueAsync(AccountSettingNames.IsSelfRegistrationEnabled);
    }
}
