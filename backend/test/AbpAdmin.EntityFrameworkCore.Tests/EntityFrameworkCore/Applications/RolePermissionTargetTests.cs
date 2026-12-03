using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using AbpAdmin.Menus;
using AbpAdmin.Tenants;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class RolePermissionTargetTests : AbpAdminEntityFrameworkCoreTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Role_Read_Leaves_Tenant_Menu_Provisioning_To_The_Sidebar(bool danglingPackage)
    {
        var units = GetRequiredService<UnitOfWorkManager>();
        var dbProvider = GetRequiredService<IDbContextProvider<AbpAdminDbContext>>();
        var package = new TenantPackage(Guid.NewGuid(), "role-review-package");
        var template = new Menu(Guid.NewGuid(), null, null, MenuTypeEnum.Menu, "角色权限测试菜单",
            name: "rolePermissionTest", path: "/role-permission-menu-test");
        package.SetMenus([danglingPackage ? Guid.NewGuid() : template.Id], GetRequiredService<IGuidGenerator>());

        IdentityRole role;
        using (var seed = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true))
        {
            var db = await dbProvider.GetDbContextAsync();
            var tenant = await GetRequiredService<ITenantManager>().CreateAsync("role-review-tenant");
            tenant.SetProperty(AbpAdminTenantConsts.PackageIdPropertyName, package.Id.ToString());
            role = new IdentityRole(Guid.NewGuid(), "unprovisioned-menu-reviewer", tenant.Id);
            db.AddRange(template, package, tenant, role);
            await seed.CompleteAsync();
        }

        using var tenantScope = GetRequiredService<ICurrentTenant>().Change(role.TenantId);
        using (var read = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true))
        {
            var result = await GetRequiredService<IRolePermissionAppService>().GetAsync(role.Id, role.Name);
            result.Groups.SelectMany(group => group.Permissions).ShouldContain(p => p.Name == IdentityPermissions.Roles.Default);
            (await GetRequiredService<MenuManager>().GetNavigationMenusAsync()).ShouldBeEmpty();
            await read.CompleteAsync();
        }

        // Verify that the sidebar still provisions valid packages and rejects dangling references.
        var sidebar = GetRequiredService<IMyMenuAppService>();
        if (danglingPackage)
        {
            var error = await Should.ThrowAsync<BusinessException>(() => sidebar.GetAsync());
            error.Code.ShouldBe(AbpAdminDomainErrorCodes.Menus.PackageMenusDangling);
        }
        else
        {
            (await sidebar.GetAsync()).Items.ShouldHaveSingleItem().Path.ShouldBe(template.Path);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rejects_A_Stale_Name_Foreign_Tenant_And_Legacy_Duplicates(bool forUpdate)
    {
        // The shared test manager disables transactions. Its underlying ABP manager still
        // links the identity and grant DbContexts to the same production-style transaction.
        using var uow = GetRequiredService<UnitOfWorkManager>().Begin(
            new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true);
        var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        var role = new IdentityRole(Guid.NewGuid(), "quality-reviewer");
        var foreign = new IdentityRole(Guid.NewGuid(), role.Name, Guid.NewGuid());
        db.Roles.AddRange(role, foreign);
        await db.SaveChangesAsync();

        var service = GetRequiredService<IRolePermissionAppService>();
        Task Access(Guid id, string name) => forUpdate
            ? service.UpdateAsync(id, new UpdateRolePermissionsDto { ExpectedRoleName = name, Permissions = [] })
            : service.GetAsync(id, name);
        await Access(role.Id, role.Name);
        var renamed = await Should.ThrowAsync<BusinessException>(() => Access(role.Id, "old-reviewer"));
        renamed.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.RolePermissionTargetChanged);
        await Should.ThrowAsync<EntityNotFoundException>(() => Access(foreign.Id, foreign.Name));
        await Should.ThrowAsync<EntityNotFoundException>(() => Access(Guid.NewGuid(), role.Name));
        using (GetRequiredService<ICurrentTenant>().Change(foreign.TenantId))
        {
            await Access(foreign.Id, foreign.Name);
            await Should.ThrowAsync<EntityNotFoundException>(() => Access(role.Id, role.Name));
        }

        db.Roles.Add(new IdentityRole(Guid.NewGuid(), role.Name.ToUpperInvariant()));
        await db.SaveChangesAsync();
        var duplicate = await Should.ThrowAsync<BusinessException>(() => Access(role.Id, role.Name));
        duplicate.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.RolePermissionNameAmbiguous);
        await uow.CompleteAsync();
    }
}
