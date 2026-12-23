using System.Collections.Generic;
using AbpAdmin.Biz.Template.Localization;
using AbpAdmin.ClientErrors;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Biz.Template.ClientErrors;

/// <summary>模块卸载后不应留下公开码。将定义移到宿主会使错误目录仍对外公布已移除的入口。</summary>
[ExposeServices(typeof(IPublicErrorDefinitionProvider))]
public class BizTemplatePublicErrorDefinitions : IPublicErrorDefinitionProvider, ISingletonDependency
{
    public IEnumerable<PublicErrorDefinition> GetDefinitions()
    {
        yield return new PublicErrorDefinition
        {
            InternalCode = BizTemplateClientErrorCodes.ProjectUnavailable,
            PublicCode = BizTemplateClientErrorCodes.ProjectUnavailablePublic,
            ResourceType = typeof(BizTemplateClientResource),
            MessageKey = "ProjectUnavailable",
            Kind = PublicErrorKind.Business,
            PublicHttpStatuses = [403, 404],
        };
    }
}
