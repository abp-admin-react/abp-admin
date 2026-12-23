using EasyAbp.Abp.Aliyun.Sms.Templates;

namespace AbpAdmin.Sms;

// 外部约束：EasyAbp 1.21 的 BaseSmsTemplate 构造函数未给只读属性赋值。修改风险：直接使用会丢失模板内容。
public class AbpAdminSmsTemplate : ISmsTemplate
{
    public string SignName { get; }

    public string TemplateCode { get; }

    public object TemplateContent { get; }

    public AbpAdminSmsTemplate(string signName, string templateCode, object templateContent)
    {
        SignName = signName;
        TemplateCode = templateCode;
        TemplateContent = templateContent;
    }
}
