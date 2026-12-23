namespace AbpAdmin.RateLimiting;

public static class OperationRateLimitingPolicyNames
{
    public const string Login = "Login";

    public const string TokenEndpoint = "TokenEndpoint";

    public const string SmsVerificationCode = "SmsVerificationCode";

    public const string SmsNotification = "SmsNotification";

    public const string EmailVerificationCode = "EmailVerificationCode";

    public const string EmailVerificationCodeVerify = "EmailVerificationCodeVerify";

    public const string SmsVerificationCodeVerify = "SmsVerificationCodeVerify";

    public const string TwoFactorCode = "TwoFactorCode";

    public const string TwoFactorCodeVerify = "TwoFactorCodeVerify";

    public const string AuditLogExport = "AuditLogExport";

    public const string FileShareDownload = "FileShareDownload";

    public const string GdprDownload = "GdprDownload";

    public const string CaptchaImage = "CaptchaImage";
}
