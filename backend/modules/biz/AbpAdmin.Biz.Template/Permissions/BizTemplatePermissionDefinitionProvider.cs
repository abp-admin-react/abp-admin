using AbpAdmin.Biz.Template.Configuration;
using AbpAdmin.Biz.Template.Localization;
using Microsoft.Extensions.Options;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;

namespace AbpAdmin.Biz.Template.Permissions;

public class BizTemplatePermissionDefinitionProvider(IOptions<BizTemplateOptions> options) : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup(BizTemplatePermissions.GroupName, L("Permission:BizTemplate"));

        var projects = group.AddPermission(BizTemplatePermissions.Projects.Default, L("Permission:Projects"));
        projects.AddChild(BizTemplatePermissions.Projects.Create, L("Permission:Create"));
        projects.AddChild(BizTemplatePermissions.Projects.Update, L("Permission:Update"));
        projects.AddChild(BizTemplatePermissions.Projects.Delete, L("Permission:Delete"));

        group.AddPermission(BizTemplatePermissions.DataScopeDemo.Default, L("Permission:DataScopeDemo"));

        group.AddPermission(
            BizTemplatePermissions.ClientErrorSample.Default,
            L("Permission:ClientErrorSample"),
            isEnabled: options.Value.EnableClientErrorSample);
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<BizTemplateResource>(name);
    }
}
