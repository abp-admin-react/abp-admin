namespace AbpAdmin.Account;

/// <summary>登录验证码图片及其验证标识。</summary>
public class CaptchaImageDto
{
    /// <summary>验证码标识，提交时随答案一起回传。</summary>
    public System.Guid Id { get; set; }

    /// <summary>data:image/png;base64,... 形式的图片。</summary>
    public string ImageDataUrl { get; set; } = default!;
}
