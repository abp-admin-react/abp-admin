using AbpAdmin.ClientErrors;
using Volo.Abp.Localization;

namespace AbpAdmin.Biz.Template.Localization;

/// <summary>客户公开错误文案必须来自静态资源。允许数据库覆盖会改变对外返回的错误信息。</summary>
[LocalizationResourceName("BizTemplateClient")]
public class BizTemplateClientResource : IClientStaticResource
{
}
