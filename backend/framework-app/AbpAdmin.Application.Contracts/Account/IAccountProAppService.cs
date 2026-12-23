using System;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Account;

/// <summary>
/// 邮箱与手机号验证、无密码登录、防枚举、双因素、模拟登录、自助注册开关。
/// </summary>
public interface IAccountProAppService : IApplicationService
{
    /// <summary>
    /// 发送邮箱确认验证码。防枚举：对未知/锁定账户返回相同形状响应但不发邮件。
    /// </summary>
    Task SendEmailConfirmationCodeAsync(SendEmailConfirmationCodeInput input);

    /// <summary>
    /// 发送手机号确认验证码。防枚举：对未知/锁定账户返回相同形状响应但不发短信。
    /// </summary>
    Task SendPhoneNumberConfirmationCodeAsync(SendPhoneNumberConfirmationCodeInput input);

    /// <summary>
    /// 校验邮箱确认验证码。成功则标记 EmailConfirmed = true。
    /// </summary>
    Task ConfirmEmailAsync(ConfirmEmailInput input);

    /// <summary>
    /// 校验手机号确认验证码。成功则标记 PhoneNumberConfirmed = true。
    /// </summary>
    Task ConfirmPhoneNumberAsync(ConfirmPhoneNumberInput input);

    /// <summary>按配置发送验证码、邮件登录链接或两者。未知或锁定账户返回相同响应，防止账号枚举。</summary>
    Task SendPasswordlessLoginCodeAsync(SendPasswordlessLoginCodeInput input);

    /// <summary>
    /// 消费邮件中的 Magic Link（或兜底验证码）换取登录令牌。匿名端点，凭据一次性。
    /// </summary>
    Task<ImpersonationResultDto> LoginWithMagicLinkAsync(LoginWithMagicLinkInput input);

    /// <summary>
    /// 获取当前用户的双因素认证状态。
    /// </summary>
    Task<TwoFactorStatusDto> GetTwoFactorStatusAsync();

    /// <summary>
    /// 启用或禁用当前用户的双因素认证。
    /// </summary>
    Task SetTwoFactorEnabledAsync(SetTwoFactorEnabledInput input);

    /// <summary>
    /// 发送双因素验证码到当前用户已确认的邮箱或手机号（收件人固定为当前登录用户）。
    /// </summary>
    Task SendTwoFactorCodeAsync(SendTwoFactorCodeInput input);

    /// <summary>
    /// 校验当前用户的双因素验证码。
    /// </summary>
    Task VerifyTwoFactorCodeAsync(VerifyTwoFactorCodeInput input);

    /// <summary>
    /// 以指定租户身份模拟登录（host 管理员专用）。
    /// </summary>
    Task<ImpersonationResultDto> ImpersonateTenantAsync(ImpersonateTenantInput input);

    /// <summary>
    /// 以指定用户身份模拟登录（管理员专用）。
    /// </summary>
    Task<ImpersonationResultDto> ImpersonateUserAsync(ImpersonateUserInput input);

    /// <summary>
    /// 返回原身份。必须提供带 impersonator claim 的当前令牌，否则 403。
    /// </summary>
    Task<ImpersonationResultDto> BackToMyAccountAsync();

    /// <summary>
    /// 进入有效权限委托（当前用户必须是委托目标）。
    /// </summary>
    Task<ImpersonationResultDto> StartDelegationAsync(Guid delegationId);

    /// <summary>查询是否允许自助注册。</summary>
    Task<bool> IsSelfRegistrationEnabledAsync();
}

public class SendEmailConfirmationCodeInput
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;
}

public class SendPhoneNumberConfirmationCodeInput
{
    [Required]
    [Phone]
    public string PhoneNumber { get; set; } = string.Empty;
}

public class ConfirmEmailInput
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Code { get; set; } = string.Empty;
}

public class ConfirmPhoneNumberInput
{
    [Required]
    [Phone]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required]
    public string Code { get; set; } = string.Empty;
}

public class SendPasswordlessLoginCodeInput
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;
}

public class LoginWithMagicLinkInput
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    /// <summary>邮件链接中的一次性登录令牌，与 Code 二选一。</summary>
    public string? MagicLinkToken { get; set; }

    /// <summary>邮件正文中的 6 位验证码，与 MagicLinkToken 二选一（链接过期/换设备时的兜底路径）。</summary>
    public string? Code { get; set; }

    /// <summary>链接自带的租户名（host 邮件为空）。服务端据此建立租户上下文，链接自包含。</summary>
    public string? TenantName { get; set; }
}

public class SendTwoFactorCodeInput
{
    /// <summary>发给当前用户的验证通道，可选 Email 或 Phone。省略时优先使用邮箱。</summary>
    public string? Provider { get; set; }
}

/// <summary>双因素认证及邮箱、手机号确认状态。</summary>
public class TwoFactorStatusDto
{
    public bool TwoFactorEnabled { get; set; }
    public bool EmailConfirmed { get; set; }
    public bool PhoneNumberConfirmed { get; set; }
}

public class SetTwoFactorEnabledInput
{
    public bool Enabled { get; set; }

    /// <summary>关闭双因素认证时须提供有效验证码，启用时无需填写。</summary>
    public string? Code { get; set; }

    /// <summary>验证码通道：Email 或 Phone。为空时优先 Email，其次 Phone。</summary>
    public string? Provider { get; set; }
}

public class VerifyTwoFactorCodeInput
{
    [Required]
    public string Code { get; set; } = string.Empty;

    /// <summary>当前用户的验证通道，省略时优先使用邮箱。</summary>
    public string? Provider { get; set; }
}

public class ImpersonateTenantInput
{
    public Guid TenantId { get; set; }
}

public class ImpersonateUserInput
{
    public Guid UserId { get; set; }
}

public class ImpersonationResultDto
{
    public string AccessToken { get; set; } = string.Empty;
    public string TokenType { get; set; } = "Bearer";
    public int ExpiresIn { get; set; }
    public string? RefreshToken { get; set; }
}
