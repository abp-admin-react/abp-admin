using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Settings;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Json;
using Volo.Abp.Settings;
using Volo.Abp.Sms;

namespace AbpAdmin.Sms;

// 外部约束：阿里云从 Text 读取模板参数 JSON，腾讯云按 TemplateParamSet 的位置取值。修改风险：复用同一消息格式会丢失参数。
public class VerificationCodeSmsMessageFactory : ITransientDependency
{
    private readonly ISettingProvider _settingProvider;
    private readonly IJsonSerializer _jsonSerializer;

    public VerificationCodeSmsMessageFactory(ISettingProvider settingProvider, IJsonSerializer jsonSerializer)
    {
        _settingProvider = settingProvider;
        _jsonSerializer = jsonSerializer;
    }

    public virtual async Task<SmsMessage> BuildAsync(string phoneNumber, string code)
    {
        var templateCode = await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.VerificationCodeTemplateCode);

        var templateParamJson = _jsonSerializer.Serialize(new Dictionary<string, string> { ["code"] = code });
        var message = new SmsMessage(phoneNumber, templateParamJson);

        if (templateCode != null)
        {
            message.Properties[AliyunSmsSender.TemplateCodePropertyKey] = templateCode;
            message.Properties[AbpAdminTencentCloudSmsSender.TemplateIdPropertyKey] = templateCode;
        }
        message.Properties[AbpAdminTencentCloudSmsSender.TemplateParamSetPropertyKey] = new[] { code };

        message.Properties[SmsMessagePropertyKeys.Purpose] = SmsMessagePropertyKeys.PurposeVerificationCode;

        return message;
    }
}
