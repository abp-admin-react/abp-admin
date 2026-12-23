using System;
using System.Threading.Tasks;
using AbpAdmin.RateLimiting;
using AbpAdmin.Settings;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Settings;
using Volo.Abp.Sms;

namespace AbpAdmin.Sms;

[ExposeServices(typeof(SmsSenderResolver))]
public class SmsSenderResolver : ISmsSender, ITransientDependency
{
    private readonly ISettingProvider _settingProvider;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOperationRateLimitingChecker _rateLimitingChecker;

    public SmsSenderResolver(
        ISettingProvider settingProvider,
        IServiceProvider serviceProvider,
        IOperationRateLimitingChecker rateLimitingChecker)
    {
        _settingProvider = settingProvider;
        _serviceProvider = serviceProvider;
        _rateLimitingChecker = rateLimitingChecker;
    }

    public virtual async Task SendAsync(SmsMessage smsMessage)
    {
        var policy = SmsMessagePropertyReader.GetString(smsMessage, SmsMessagePropertyKeys.Purpose)
            == SmsMessagePropertyKeys.PurposeVerificationCode
            ? SmsRateLimitingPolicies.VerificationCode
            : SmsRateLimitingPolicies.Notification;
        await _rateLimitingChecker.CheckAsync(policy, smsMessage.PhoneNumber);

        var provider = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.Provider);

        var sender = provider switch
        {
            AbpAdminSmsProviders.Aliyun => (ISmsSender)_serviceProvider.GetRequiredService<AliyunSmsSender>(),
            AbpAdminSmsProviders.TencentCloud => _serviceProvider.GetRequiredService<AbpAdminTencentCloudSmsSender>(),
            _ => _serviceProvider.GetRequiredService<NullAbpAdminSmsSender>(),
        };

        await sender.SendAsync(smsMessage);
    }
}
