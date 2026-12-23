using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Http;
using AbpAdmin.Settings;
using EasyAbp.Abp.TencentCloud.Common;
using EasyAbp.Abp.TencentCloud.Common.Requester;
using EasyAbp.Abp.TencentCloud.Sms.SendSms;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Settings;
using Volo.Abp.Sms;

namespace AbpAdmin.Sms;

[ExposeServices(typeof(AbpAdminTencentCloudSmsSender))]
public class AbpAdminTencentCloudSmsSender : ISmsSender, ITransientDependency
{
    public const string TemplateIdPropertyKey = "TemplateID";
    public const string TemplateParamSetPropertyKey = "TemplateParamSet";

    private readonly ISettingProvider _settingProvider;
    private readonly ITencentCloudApiRequester _requester;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AbpAdminTencentCloudSmsSender> _logger;

    public AbpAdminTencentCloudSmsSender(
        ISettingProvider settingProvider,
        ITencentCloudApiRequester requester,
        IConfiguration configuration,
        ILogger<AbpAdminTencentCloudSmsSender> logger)
    {
        _settingProvider = settingProvider;
        _requester = requester;
        _configuration = configuration;
        _logger = logger;
    }

    public virtual async Task SendAsync(SmsMessage smsMessage)
    {
        var templateId = SmsMessagePropertyReader.GetString(smsMessage, TemplateIdPropertyKey);
        var appid = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.TencentCloudSmsSdkAppid);
        var secretId = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.TencentCloudSecretId);
        var secretKey = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.TencentCloudSecretKey);

        if (string.IsNullOrWhiteSpace(secretId) || string.IsNullOrWhiteSpace(secretKey) || string.IsNullOrWhiteSpace(appid))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.SmsTencentCloudCredentialNotConfigured);
        }

        if (string.IsNullOrWhiteSpace(templateId))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.SmsTemplateNotConfigured)
                .WithData("Provider", AbpAdminSmsProviders.TencentCloud);
        }

        var endPoint = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.TencentCloudEndPoint);
        var sign = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.TencentCloudSign);
        var region = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.TencentCloudRegion);

        if (!string.IsNullOrWhiteSpace(endPoint))
        {
            var endPointUrl = endPoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                              endPoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? endPoint
                : $"https://{endPoint.TrimEnd('/')}/";
            var blockedHost = await SafeHttpUrl.GetBlockedHostAsync(endPointUrl, _configuration, "Sms:AllowIntranetTargets");
            if (blockedHost != null)
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.SmsEndpointBlocked)
                    .WithData("Host", blockedHost);
            }
        }

        var phoneNumber = smsMessage.PhoneNumber.StartsWith("1") && smsMessage.PhoneNumber.Length == 11
            ? "+86" + smsMessage.PhoneNumber
            : smsMessage.PhoneNumber;

        var request = new SendSmsRequest(
            new[] { phoneNumber },
            templateId,
            appid,
            sign,
            SmsMessagePropertyReader.GetStringArray(smsMessage, TemplateParamSetPropertyKey));

        var response = await _requester.SendRequestAsync<SendSmsResponse>(request, endPoint, new AbpTencentCloudCommonOptions
        {
            SecretId = secretId,
            SecretKey = secretKey,
            Region = region
        });

        string? errorCode = null;
        string? errorMessage = null;
        if (response.Error != null)
        {
            errorCode = response.Error.Code;
            errorMessage = response.Error.Message;
        }
        else if (response.SendStatusSet is { Count: > 0 } && response.SendStatusSet.First().Code != "Ok")
        {
            errorCode = response.SendStatusSet.First().Code;
            errorMessage = response.SendStatusSet.First().Message;
        }

        if (errorCode != null)
        {
            _logger.LogWarning("腾讯云短信发送失败：[{Code}] {Message}，手机号 {PhoneNumber}",
                errorCode, errorMessage, AbpAdminSmsLogMasker.MaskPhoneNumber(smsMessage.PhoneNumber));
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.SmsSendFailed)
                .WithData("Provider", AbpAdminSmsProviders.TencentCloud)
                .WithData("ProviderError", $"[{errorCode}] {errorMessage}");
        }
    }
}
