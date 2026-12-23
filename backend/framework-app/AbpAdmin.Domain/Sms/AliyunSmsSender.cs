using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Settings;
using EasyAbp.Abp.Aliyun.Sms.Services;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Json;
using Volo.Abp.Settings;
using Volo.Abp.Sms;

namespace AbpAdmin.Sms;

[ExposeServices(typeof(AliyunSmsSender))]
public class AliyunSmsSender : ISmsSender, ITransientDependency
{
    public const string SignNamePropertyKey = "SignName";
    public const string TemplateCodePropertyKey = "TemplateCode";

    private readonly AliyunSmsService _smsService;
    private readonly IJsonSerializer _jsonSerializer;
    private readonly ISettingProvider _settingProvider;
    private readonly ILogger<AliyunSmsSender> _logger;

    public AliyunSmsSender(
        AliyunSmsService smsService,
        IJsonSerializer jsonSerializer,
        ISettingProvider settingProvider,
        ILogger<AliyunSmsSender> logger)
    {
        _smsService = smsService;
        _jsonSerializer = jsonSerializer;
        _settingProvider = settingProvider;
        _logger = logger;
    }

    public virtual async Task SendAsync(SmsMessage smsMessage)
    {
        var signName = SmsMessagePropertyReader.GetString(smsMessage, SignNamePropertyKey)
            ?? await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.AliyunSignName);
        var templateCode = SmsMessagePropertyReader.GetString(smsMessage, TemplateCodePropertyKey);

        if (string.IsNullOrWhiteSpace(signName) || string.IsNullOrWhiteSpace(templateCode))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.SmsTemplateNotConfigured)
                .WithData("Provider", AbpAdminSmsProviders.Aliyun);
        }

        var accessKeyId = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.AliyunAccessKeyId);
        var accessKeySecret = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.AliyunAccessKeySecret);
        if (string.IsNullOrWhiteSpace(accessKeyId) || string.IsNullOrWhiteSpace(accessKeySecret))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.SmsAliyunCredentialNotConfigured);
        }

        object templateContent;
        try
        {
            templateContent = _jsonSerializer.Deserialize<Dictionary<string, string>>(smsMessage.Text);
        }
        catch (Exception ex)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.SmsTemplateNotConfigured)
                .WithData("Provider", AbpAdminSmsProviders.Aliyun)
                .WithData("Reason", "Text 必须是模板参数 JSON")
                .WithData("Exception", ex.Message);
        }

        var response = await _smsService.SendMessageAsync(
            smsMessage.PhoneNumber,
            new AbpAdminSmsTemplate(signName, templateCode, templateContent));

        if (response.Code != "OK")
        {
            _logger.LogWarning("阿里云短信发送失败：[{Code}] {Message}，手机号 {PhoneNumber}",
                response.Code, response.Message, AbpAdminSmsLogMasker.MaskPhoneNumber(smsMessage.PhoneNumber));
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.SmsSendFailed)
                .WithData("Provider", AbpAdminSmsProviders.Aliyun)
                .WithData("ProviderError", $"[{response.Code}] {response.Message}");
        }
    }
}
