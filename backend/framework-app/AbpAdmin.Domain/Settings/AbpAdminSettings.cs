namespace AbpAdmin.Settings;

public static class AbpAdminSettings
{
    private const string Prefix = "AbpAdmin";

    public static class System
    {
        public const string SiteTitle = Prefix + ".SiteTitle";

        public const string MaintenanceMode = Prefix + ".MaintenanceMode";

        public const string MaxPageSize = Prefix + ".MaxPageSize";

        public const string DefaultTheme = Prefix + ".DefaultTheme";

        public const string WelcomeMessage = Prefix + ".WelcomeMessage";
    }

    public static class Audit
    {
        public const string ExpiredItemDeletionEnabled = Prefix + ".Audit.ExpiredItemDeletionEnabled";

        public const string ExpiredItemDeletionPeriodDays = Prefix + ".Audit.ExpiredItemDeletionPeriodDays";
    }

    public static class Account
    {
        public const string PasswordlessLoginMode = Prefix + ".Account.PasswordlessLoginMode";

        public const string PasswordlessLoginTokenLifetimeSeconds = Prefix + ".Account.PasswordlessLoginTokenLifetimeSeconds";

        public const string PreventEmailEnumeration = Prefix + ".Account.PreventEmailEnumeration";

        public const string SessionCleanupInactiveDays = Prefix + ".Identity.SessionCleanupInactiveDays";

        public const string PreventConcurrentLoginMode = Prefix + ".Identity.PreventConcurrentLoginMode";

        public const string IdleSessionTimeoutMinutes = Prefix + ".Account.IdleSessionTimeoutMinutes";

        public const string CaptchaEnabled = Prefix + ".Account.Captcha.Enabled";

        public const string CaptchaProvider = Prefix + ".Account.Captcha.Provider";

        public const string CaptchaSiteKey = Prefix + ".Account.Captcha.SiteKey";

        public const string CaptchaSecretKey = Prefix + ".Account.Captcha.SecretKey";

        public const string ExternalLoginGitHubEnabled = Prefix + ".Account.ExternalLogin.GitHub.Enabled";

        public const string ExternalLoginGitHubClientId = Prefix + ".Account.ExternalLogin.GitHub.ClientId";

        public const string ExternalLoginGitHubClientSecret = Prefix + ".Account.ExternalLogin.GitHub.ClientSecret";

        public const string ExternalLoginMicrosoftEnabled = Prefix + ".Account.ExternalLogin.Microsoft.Enabled";

        public const string ExternalLoginMicrosoftClientId = Prefix + ".Account.ExternalLogin.Microsoft.ClientId";

        public const string ExternalLoginMicrosoftClientSecret = Prefix + ".Account.ExternalLogin.Microsoft.ClientSecret";

        public const string ExternalLoginWeixinEnabled = Prefix + ".Account.ExternalLogin.Weixin.Enabled";

        public const string ExternalLoginWeixinClientId = Prefix + ".Account.ExternalLogin.Weixin.ClientId";

        public const string ExternalLoginWeixinClientSecret = Prefix + ".Account.ExternalLogin.Weixin.ClientSecret";

        public const string ExternalLoginGoogleEnabled = Prefix + ".Account.ExternalLogin.Google.Enabled";

        public const string ExternalLoginGoogleClientId = Prefix + ".Account.ExternalLogin.Google.ClientId";

        public const string ExternalLoginGoogleClientSecret = Prefix + ".Account.ExternalLogin.Google.ClientSecret";
    }

    public static class Saas
    {
        public const string EnableTenantBasedConnectionStringManagement = Prefix + ".Saas.EnableTenantBasedConnectionStringManagement";
    }

    public static class Sms
    {
        public const string Provider = Prefix + ".Sms.Provider";

        public const string AliyunAccessKeyId = Prefix + ".Sms.Aliyun.AccessKeyId";

        public const string AliyunAccessKeySecret = Prefix + ".Sms.Aliyun.AccessKeySecret";

        public const string AliyunSignName = Prefix + ".Sms.Aliyun.SignName";

        public const string TencentCloudSecretId = Prefix + ".Sms.TencentCloud.SecretId";

        public const string TencentCloudSecretKey = Prefix + ".Sms.TencentCloud.SecretKey";

        public const string TencentCloudEndPoint = Prefix + ".Sms.TencentCloud.EndPoint";

        public const string TencentCloudRegion = Prefix + ".Sms.TencentCloud.Region";

        public const string TencentCloudSmsSdkAppid = Prefix + ".Sms.TencentCloud.SmsSdkAppid";

        public const string TencentCloudSign = Prefix + ".Sms.TencentCloud.Sign";

        public const string VerificationCodeTemplateCode = Prefix + ".Sms.VerificationCode.TemplateCode";
    }
}
