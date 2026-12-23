using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Sms;

namespace AbpAdmin.Sms;

[ExposeServices(typeof(NullAbpAdminSmsSender))]
public class NullAbpAdminSmsSender : ISmsSender, ITransientDependency
{
    private readonly ILogger<NullAbpAdminSmsSender> _logger;

    public NullAbpAdminSmsSender(ILogger<NullAbpAdminSmsSender> logger)
    {
        _logger = logger;
    }

    public Task SendAsync(SmsMessage smsMessage)
    {
        _logger.LogWarning(
            "短信厂商未配置（设置项 AbpAdmin.Sms.Provider 为 Null 或未设置），消息未发送。手机号：{PhoneNumber}",
            AbpAdminSmsLogMasker.MaskPhoneNumber(smsMessage.PhoneNumber));
        return Task.CompletedTask;
    }
}
