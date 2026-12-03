using System.Collections.Generic;
using AbpAdmin.Menus;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Ordering.Permissions;

[ExposeServices(typeof(IRolePermissionUsageContributor))]
public sealed class OrderingRolePermissionUsageContributor : IRolePermissionUsageContributor, ITransientDependency
{
    public IEnumerable<RolePermissionPageBinding> GetPageBindings() =>
        [new("AbpAdmin.SettingUi.Update", "/collection/orders")];
}
