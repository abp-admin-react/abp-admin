using System;
using System.Threading.Tasks;
using AbpAdmin.DataScopes;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreRoleDataScopeAppServiceTests : RoleDataScopeAppServiceTests<AbpAdminEntityFrameworkCoreTestModule>
{
    [Fact]
    public async Task Host_cannot_persist_duplicate_employee_scopes_even_without_the_application_service()
    {
        using var write = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        var role = $"host-{Guid.NewGuid():N}";
        db.Set<RoleDataScope>().AddRange(
            new RoleDataScope(Guid.NewGuid(), role, DataScopeTypeEnum.All),
            new RoleDataScope(Guid.NewGuid(), role, DataScopeTypeEnum.SelfOnly, purpose: DataScopePurposeEnum.Employees));
        await db.SaveChangesAsync();
        db.Set<RoleDataScope>().Add(new RoleDataScope(Guid.NewGuid(), role, DataScopeTypeEnum.All,
            purpose: DataScopePurposeEnum.Employees));
        var error = await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync());
        error.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }
}
