using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Biz.Template.Configuration;
using AbpAdmin.Biz.Template.Permissions;
using AbpAdmin.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace AbpAdmin.Biz.Template.ClientErrors;

public class BizTemplateClientErrorSamplePermissionTests : BizTemplateTestBase
{
    [Fact]
    public async Task Disabled_Sample_Keeps_An_Inactive_Permission_Definition()
    {
        var manager = ServiceProvider.GetRequiredService<IPermissionDefinitionManager>();
        var groups = await manager.GetGroupsAsync();
        var group = groups.Single(item => item.Name == BizTemplatePermissions.GroupName);

        var permission = group.Permissions.SingleOrDefault(
            item => item.Name == BizTemplatePermissions.ClientErrorSample.Default);

        permission.ShouldNotBeNull();
        permission!.Children.ShouldBeEmpty();
        permission.IsEnabled.ShouldBeFalse();
        permission.IsAvailableToRoles(MultiTenancySides.Host).ShouldBeFalse();
    }

    [Fact]
    public void Enabling_The_Sample_Also_Enables_The_Permission_Definition()
    {
        var context = new PermissionDefinitionContext(ServiceProvider);
        new BizTemplatePermissionDefinitionProvider(Options.Create(new BizTemplateOptions
        {
            EnableClientErrorSample = true
        })).Define(context);

        var permission = context.GetPermissionOrNull(BizTemplatePermissions.ClientErrorSample.Default);
        permission.ShouldNotBeNull().IsEnabled.ShouldBeTrue();
        permission.IsAvailableToRoles(MultiTenancySides.Host).ShouldBeTrue();
    }
}
