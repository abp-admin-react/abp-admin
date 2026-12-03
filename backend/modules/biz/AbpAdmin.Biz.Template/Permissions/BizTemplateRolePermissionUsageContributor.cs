using System.Collections.Generic;
using AbpAdmin.Biz.Template.Localization;
using AbpAdmin.Menus;
using Microsoft.Extensions.Localization;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Biz.Template.Permissions;

[ExposeServices(typeof(IRolePermissionUsageContributor))]
public sealed class BizTemplateRolePermissionUsageContributor(IStringLocalizer<BizTemplateResource> text)
    : IRolePermissionUsageContributor, ITransientDependency
{
    private const string DataScopePage = "/biz-template/data-scope";

    public IEnumerable<RolePermissionUsage> GetUsages() =>
    [
        new(BizTemplatePermissions.Projects.Default, text["Usage:ProjectApi"], text["Usage:ViewProjects"], false),
        new(BizTemplatePermissions.Projects.Create, text["Usage:ProjectApi"], text["Usage:CreateProject"], false),
        new(BizTemplatePermissions.Projects.Update, text["Usage:ProjectApi"], text["Usage:UpdateProject"], false),
        new(BizTemplatePermissions.Projects.Delete, text["Usage:ProjectApi"], text["Usage:DeleteProject"], false),
        new(BizTemplatePermissions.DataScopeDemo.Default, text["Usage:DataScope"], text["Usage:ManageDemo"], false,
            "/administration/identity/roles", DataScopePage),
        new(BizTemplatePermissions.ClientErrorSample.Default, text["Usage:DevTools"], text["Usage:ClientSample"], false,
            "/framework/customer-errors-demo")
    ];

    public IEnumerable<RolePermissionPageBinding> GetPageBindings() =>
    [
        new("AbpAdmin.DataScopes.Manage", DataScopePage),
        new("AbpIdentity.Roles", DataScopePage)
    ];
}
