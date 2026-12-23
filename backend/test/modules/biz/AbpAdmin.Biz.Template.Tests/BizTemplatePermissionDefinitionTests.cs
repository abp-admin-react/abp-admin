using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Biz.Template.Permissions;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Authorization.Permissions;
using Xunit;

namespace AbpAdmin.Biz.Template;

public class BizTemplatePermissionDefinitionTests : BizTemplateTestBase
{
    [Fact]
    public async Task BizTemplate_Group_Should_Define_Projects_With_Children()
    {
        var manager = ServiceProvider.GetRequiredService<IPermissionDefinitionManager>();
        var groups = await manager.GetGroupsAsync();

        var group = groups.SingleOrDefault(g => g.Name == BizTemplatePermissions.GroupName);
        Assert.NotNull(group);

        var projects = group!.Permissions.SingleOrDefault(p => p.Name == BizTemplatePermissions.Projects.Default);
        Assert.NotNull(projects);

        var children = projects!.Children.Select(c => c.Name).ToList();
        Assert.Equal(
            new[]
            {
                BizTemplatePermissions.Projects.Create,
                BizTemplatePermissions.Projects.Update,
                BizTemplatePermissions.Projects.Delete
            },
            children);
    }
}
