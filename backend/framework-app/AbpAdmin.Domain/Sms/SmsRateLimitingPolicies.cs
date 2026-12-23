namespace AbpAdmin.Sms;

public static class SmsRateLimitingPolicies
{
    public const string VerificationCode = RateLimiting.OperationRateLimitingPolicyNames.SmsVerificationCode;

    public const string Notification = RateLimiting.OperationRateLimitingPolicyNames.SmsNotification;
}

public static class SmsMessagePropertyKeys
{
    public const string Purpose = "Purpose";

    public const string PurposeVerificationCode = "VerificationCode";
}
