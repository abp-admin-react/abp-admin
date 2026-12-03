using AbpAdmin.Biz.Template.Configuration;
using AbpAdmin.Biz.Template.Localization;
using Microsoft.Extensions.Options;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;

namespace AbpAdmin.Biz.Template.Permissions;

/// <summary>
/// 模块自带权限定义：不往框架 AbpAdminPermissionDefinitionProvider 里加业务权限，
/// 权限显示名随模块本地化资源走（业务归业务）。
/// </summary>
public class BizTemplatePermissionDefinitionProvider(IOptions<BizTemplateOptions> options) : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup(BizTemplatePermissions.GroupName, L("Permission:BizTemplate"));

        var projects = group.AddPermission(BizTemplatePermissions.Projects.Default, L("Permission:Projects"));
        projects.AddChild(BizTemplatePermissions.Projects.Create, L("Permission:Create"));
        projects.AddChild(BizTemplatePermissions.Projects.Update, L("Permission:Update"));
        projects.AddChild(BizTemplatePermissions.Projects.Delete, L("Permission:Delete"));

        // 数据权限示例：消费框架数据范围基建的最小业务面（见 BizDataScopeDemoAppService）
        group.AddPermission(BizTemplatePermissions.DataScopeDemo.Default, L("Permission:DataScopeDemo"));

        // 样例端点和权限定义使用同一部署开关。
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
