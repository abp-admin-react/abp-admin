using System;
using AbpAdmin.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AbpAdmin.ModuleConfigurators;

internal static class RateLimitingConfigurator
{
    public static void ConfigureOperationRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection(OperationRateLimitingSettings.SectionName)
                                    .Get<OperationRateLimitingSettings>() ?? new OperationRateLimitingSettings();

        services.Configure<AbpAdminOperationRateLimitingOptions>(options =>
        {
            options.IsEnabled = settings.IsEnabled;

            void AddIpPolicy(string name, int minutes, int maxCount) =>
                options.AddPolicy(name, policy => policy.AddRule(r => r.PartitionByClientIp()
                    .WithFixedWindow(TimeSpan.FromMinutes(minutes), maxCount)
                    .WithName(name + "ByIp")));

            void AddRecipientPolicy(string name, Action<OperationRateLimitingRuleBuilder> partition,
                TimeSpan duration, int maxCount, int ipMaxCount) =>
                options.AddPolicy(name, policy => policy
                    .AddRule(r =>
                    {
                        partition(r);
                        r.WithFixedWindow(duration, maxCount).WithMultiTenancy();
                    })
                    .AddRule(r => r.PartitionByClientIp().WithFixedWindow(duration, ipMaxCount).WithName(name + "ByIp")));

            options.AddPolicy(OperationRateLimitingPolicyNames.Login, policy => policy
                .AddRule(r => r.PartitionByClientIp()
                    .WithFixedWindow(TimeSpan.FromMinutes(settings.Login.IpDurationMinutes), settings.Login.IpMaxCount)
                    .WithName("LoginByIp"))
                .AddRule(r => r.PartitionByEmail()
                    .WithFixedWindow(TimeSpan.FromMinutes(settings.Login.EmailDurationMinutes), settings.Login.EmailMaxCount)
                    .WithName("LoginByEmail")));

            AddIpPolicy(OperationRateLimitingPolicyNames.TokenEndpoint,
                settings.TokenEndpoint.IpDurationMinutes, settings.TokenEndpoint.IpMaxCount);

            AddRecipientPolicy(OperationRateLimitingPolicyNames.SmsVerificationCode, r => r.PartitionByPhoneNumber(),
                TimeSpan.FromHours(settings.SmsVerificationCode.DurationHours),
                settings.SmsVerificationCode.MaxCount, settings.SmsVerificationCode.IpMaxCount);

            AddRecipientPolicy(OperationRateLimitingPolicyNames.SmsNotification, r => r.PartitionByPhoneNumber(),
                TimeSpan.FromHours(settings.SmsNotification.DurationHours),
                settings.SmsNotification.MaxCount, settings.SmsNotification.IpMaxCount);

            AddRecipientPolicy(OperationRateLimitingPolicyNames.EmailVerificationCode, r => r.PartitionByEmail(),
                TimeSpan.FromHours(settings.EmailVerificationCode.DurationHours),
                settings.EmailVerificationCode.MaxCount, settings.EmailVerificationCode.IpMaxCount);

            AddRecipientPolicy(OperationRateLimitingPolicyNames.EmailVerificationCodeVerify, r => r.PartitionByEmail(),
                TimeSpan.FromMinutes(settings.VerificationCodeVerify.DurationMinutes),
                settings.VerificationCodeVerify.MaxCount, settings.VerificationCodeVerify.IpMaxCount);
            AddRecipientPolicy(OperationRateLimitingPolicyNames.SmsVerificationCodeVerify, r => r.PartitionByPhoneNumber(),
                TimeSpan.FromMinutes(settings.VerificationCodeVerify.DurationMinutes),
                settings.VerificationCodeVerify.MaxCount, settings.VerificationCodeVerify.IpMaxCount);

            options.AddPolicy(OperationRateLimitingPolicyNames.TwoFactorCode, policy => policy
                .AddRule(r => r.PartitionByParameter()
                    .WithFixedWindow(TimeSpan.FromMinutes(settings.TwoFactorCode.DurationMinutes), settings.TwoFactorCode.MaxCount)
                    .WithMultiTenancy()));
            options.AddPolicy(OperationRateLimitingPolicyNames.TwoFactorCodeVerify, policy => policy
                .AddRule(r => r.PartitionByParameter()
                    .WithFixedWindow(TimeSpan.FromMinutes(settings.VerificationCodeVerify.DurationMinutes), settings.VerificationCodeVerify.MaxCount)
                    .WithMultiTenancy()));

            options.AddPolicy(OperationRateLimitingPolicyNames.AuditLogExport, policy => policy
                .AddRule(r => r.PartitionByCurrentUser()
                    .WithFixedWindow(TimeSpan.FromDays(settings.AuditLogExport.DurationDays), settings.AuditLogExport.MaxCount)
                    .WithMultiTenancy()));

            AddIpPolicy(OperationRateLimitingPolicyNames.FileShareDownload,
                settings.FileShareDownload.IpDurationMinutes, settings.FileShareDownload.IpMaxCount);

            AddIpPolicy(OperationRateLimitingPolicyNames.GdprDownload,
                settings.GdprDownload.IpDurationMinutes, settings.GdprDownload.IpMaxCount);

            AddIpPolicy(OperationRateLimitingPolicyNames.CaptchaImage,
                settings.CaptchaImage.IpDurationMinutes, settings.CaptchaImage.IpMaxCount);
        });

        services.AddTransient<IOperationRateLimitingChecker, OperationRateLimitingChecker>();
        services.AddTransient<IOperationRateLimitingStore, DistributedCacheOperationRateLimitingStore>();
        services.AddTransient<IOperationRateLimitingFormatter, DefaultOperationRateLimitingFormatter>();
        services.AddTransient<IOperationRateLimitingPolicyProvider, DefaultOperationRateLimitingPolicyProvider>();
        services.AddTransient<FixedWindowRateLimitingRule>();

        services.AddTransient<RateLimiting.PartitionKeyResolvers.ParameterOperationRateLimitingPartitionKeyResolver>();
        services.AddTransient<RateLimiting.PartitionKeyResolvers.CurrentUserOperationRateLimitingPartitionKeyResolver>();
        services.AddTransient<RateLimiting.PartitionKeyResolvers.CurrentTenantOperationRateLimitingPartitionKeyResolver>();
        services.AddTransient<RateLimiting.PartitionKeyResolvers.ClientIpOperationRateLimitingPartitionKeyResolver>();
        services.AddTransient<RateLimiting.PartitionKeyResolvers.EmailOperationRateLimitingPartitionKeyResolver>();
        services.AddTransient<RateLimiting.PartitionKeyResolvers.PhoneNumberOperationRateLimitingPartitionKeyResolver>();
    }
}
