namespace AbpAdmin.Account;

public static class AbpAdminAccountConsts
{
    public const int AntiEnumerationDelayMinMs = 200;
    public const int AntiEnumerationDelayMaxMs = 500;

    public const int LockoutDurationYears = 100;
    public const int RecoveryCodeCount = 10;
    public const int PasswordlessTokenLifetimeDefaultSeconds = 90;
    public const int PasswordlessTokenLifetimeMinSeconds = 30;
    public const int PasswordlessTokenLifetimeMaxSeconds = 86400;
}
