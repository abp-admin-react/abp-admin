using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.Roles;

namespace AbpAdmin.Identity;

/// <summary>本地和外部注册都通过 AddDefaultRolesAsync 查询默认角色。旧数据中的 admin 只能显式分配。</summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IIdentityRoleRepository))]
public class AbpAdminIdentityRoleRepository(IDbContextProvider<IIdentityDbContext> dbContextProvider)
    : EfCoreIdentityRoleRepository(dbContextProvider), ITransientDependency
{
    public override async Task<List<IdentityRole>> GetDefaultOnesAsync(
        bool includeDetails = false, CancellationToken cancellationToken = default)
    {
        var defaults = await base.GetDefaultOnesAsync(includeDetails, cancellationToken);
        defaults.RemoveAll(role => string.Equals(role.Name, AbpRoleConsts.AdminRoleName, StringComparison.OrdinalIgnoreCase));
        return defaults;
    }
}
