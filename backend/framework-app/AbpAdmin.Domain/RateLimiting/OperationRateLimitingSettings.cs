namespace AbpAdmin.RateLimiting;

public class OperationRateLimitingSettings
{
    public const string SectionName = "OperationRateLimiting";

    public bool IsEnabled { get; set; } = true;

    public LoginPolicySettings Login { get; set; } = new();

    public TokenEndpointPolicySettings TokenEndpoint { get; set; } = new();

    public SmsVerificationCodePolicySettings SmsVerificationCode { get; set; } = new();

    public SmsNotificationPolicySettings SmsNotification { get; set; } = new();

    public EmailVerificationCodePolicySettings EmailVerificationCode { get; set; } = new();

    public VerificationCodeVerifyPolicySettings VerificationCodeVerify { get; set; } = new();

    public TwoFactorCodePolicySettings TwoFactorCode { get; set; } = new();

    public AuditLogExportPolicySettings AuditLogExport { get; set; } = new();

    public FileShareDownloadPolicySettings FileShareDownload { get; set; } = new();

    public GdprDownloadPolicySettings GdprDownload { get; set; } = new();

    public CaptchaImagePolicySettings CaptchaImage { get; set; } = new();
}

public class LoginPolicySettings
{
    public int IpMaxCount { get; set; } = 20;
    public int IpDurationMinutes { get; set; } = 15;
    public int EmailMaxCount { get; set; } = 5;
    public int EmailDurationMinutes { get; set; } = 15;
}

public class TokenEndpointPolicySettings
{
    public int IpMaxCount { get; set; } = 300;
    public int IpDurationMinutes { get; set; } = 5;
}

public class SmsVerificationCodePolicySettings
{
    public int MaxCount { get; set; } = 3;
    public int DurationHours { get; set; } = 1;

    public int IpMaxCount { get; set; } = 3;
}

public class SmsNotificationPolicySettings
{
    public int MaxCount { get; set; } = 20;
    public int DurationHours { get; set; } = 1;

    public int IpMaxCount { get; set; } = 20;
}

public class EmailVerificationCodePolicySettings
{
    public int MaxCount { get; set; } = 5;
    public int DurationHours { get; set; } = 1;

    public int IpMaxCount { get; set; } = 30;
}

public class VerificationCodeVerifyPolicySettings
{
    public int MaxCount { get; set; } = 5;
    public int DurationMinutes { get; set; } = 10;

    public int IpMaxCount { get; set; } = 30;
}

public class TwoFactorCodePolicySettings
{
    public int MaxCount { get; set; } = 5;
    public int DurationMinutes { get; set; } = 10;
}

public class AuditLogExportPolicySettings
{
    public int MaxCount { get; set; } = 10;
    public int DurationDays { get; set; } = 1;
}

public class FileShareDownloadPolicySettings
{
    public int IpMaxCount { get; set; } = 30;
    public int IpDurationMinutes { get; set; } = 1;
}

public class GdprDownloadPolicySettings
{
    public int IpMaxCount { get; set; } = 10;
    public int IpDurationMinutes { get; set; } = 1;
}

public class CaptchaImagePolicySettings
{
    public int IpMaxCount { get; set; } = 60;
    public int IpDurationMinutes { get; set; } = 5;
}
