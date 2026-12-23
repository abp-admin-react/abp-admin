using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using AbpAdmin.Menus;
using AbpAdmin.Notifications;
using AbpAdmin.Tenants;
using EasyAbp.NotificationService.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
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
    [Fact]
    public async Task Direct_user_writes_require_a_live_target_in_the_current_tenant_even_without_query_filters()
    {
        using var work = GetRequiredService<UnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        var tenantId = Guid.NewGuid();
        var host = new IdentityUser(Guid.NewGuid(), "host-target", "host-target@test.local");
        var foreign = new IdentityUser(Guid.NewGuid(), "other-target", "other-target@test.local", tenantId);
        db.Users.AddRange(host, foreign);
        await db.SaveChangesAsync();
        var target = GetRequiredService<IDirectUserPermissionTarget>();
        using var noFilter = GetRequiredService<IDataFilter<IMultiTenant>>().Disable();
        await target.LockAsync(host.Id);
        await Should.ThrowAsync<EntityNotFoundException>(() => target.LockAsync(foreign.Id));
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            await target.LockAsync(foreign.Id);
            await Should.ThrowAsync<EntityNotFoundException>(() => target.LockAsync(host.Id));
        }
        await db.Users.Where(user => user.Id == host.Id).ExecuteUpdateAsync(
            setter => setter.SetProperty(user => user.IsDeleted, true));
        await Should.ThrowAsync<EntityNotFoundException>(() => target.LockAsync(host.Id));
        await work.RollbackAsync();
    }

    [Fact]
    public async Task Advisory_locks_require_an_active_transaction()
    {
        using var work = GetRequiredService<UnitOfWorkManager>().Begin(requiresNew: true, isTransactional: false);
        var seed = GetRequiredService<IAdminRoleSeedLock>();
        var menu = GetRequiredService<IMenuTreeWriteLock>();
        var retry = GetRequiredService<INotificationRetryLock>();

        (await Should.ThrowAsync<InvalidOperationException>(() => seed.AcquireAsync()))
            .Message.ShouldBe("Administrator initialization requires an active transaction.");
        (await Should.ThrowAsync<InvalidOperationException>(() => menu.AcquireAsync()))
            .Message.ShouldBe("Menu structure changes require an active transaction.");
        (await Should.ThrowAsync<InvalidOperationException>(() => retry.AcquireAsync(Guid.NewGuid())))
            .Message.ShouldBe("Retrying a notification requires an active transaction.");
    }

    [Fact]
    public async Task Menu_structure_writes_serialize_per_tenant_until_transaction_ends()
    {
        var units = GetRequiredService<UnitOfWorkManager>();
        var tenant = GetRequiredService<ICurrentTenant>();
        using var owner = tenant.Change(Guid.NewGuid());
        var gate = GetRequiredService<IMenuTreeWriteLock>();
        var provider = GetRequiredService<IDbContextProvider<AbpAdminDbContext>>();
        using (var writer = units.Begin(requiresNew: true, isTransactional: true))
        {
            await gate.AcquireAsync();
            using (var concurrent = units.Begin(requiresNew: true, isTransactional: true))
            {
                var db = await provider.GetDbContextAsync();
                await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '250ms'");
                await GetRequiredService<IAdminRoleSeedLock>().AcquireAsync();
                using (tenant.Change(Guid.NewGuid()))
                {
                    await gate.AcquireAsync();
                }
                var rejected = await Should.ThrowAsync<Npgsql.PostgresException>(() => gate.AcquireAsync());
                rejected.SqlState.ShouldBe(Npgsql.PostgresErrorCodes.LockNotAvailable);
                await concurrent.RollbackAsync();
            }
            await writer.CompleteAsync();
        }
        using var next = units.Begin(requiresNew: true, isTransactional: true);
        await gate.AcquireAsync();
        await next.CompleteAsync();
    }

    [Fact]
    public async Task Notification_retries_only_block_the_same_root_in_the_same_tenant_until_rollback()
    {
        var units = GetRequiredService<UnitOfWorkManager>();
        var tenant = GetRequiredService<ICurrentTenant>();
        var retry = GetRequiredService<INotificationRetryLock>();
        var rootId = Guid.NewGuid();
        using var owner = tenant.Change(Guid.NewGuid());
        using (var writer = units.Begin(requiresNew: true, isTransactional: true))
        {
            await retry.AcquireAsync(rootId);
            using (var concurrent = units.Begin(requiresNew: true, isTransactional: true))
            {
                var db = await GetRequiredService<IDbContextProvider<INotificationServiceDbContext>>().GetDbContextAsync();
                await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '250ms'");
                await retry.AcquireAsync(Guid.NewGuid());
                using (tenant.Change(Guid.NewGuid()))
                {
                    await retry.AcquireAsync(rootId);
                }
                var rejected = await Should.ThrowAsync<Npgsql.PostgresException>(() => retry.AcquireAsync(rootId));
                rejected.SqlState.ShouldBe(Npgsql.PostgresErrorCodes.LockNotAvailable);
                await concurrent.RollbackAsync();
            }
            await writer.RollbackAsync();
        }

        using var next = units.Begin(requiresNew: true, isTransactional: true);
        await retry.AcquireAsync(rootId);
        await next.CompleteAsync();
    }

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
            result.MenuTree.ShouldBeEmpty();
            (await GetRequiredService<MenuManager>().GetNavigationMenusAsync()).ShouldBeEmpty();
            await read.CompleteAsync();
        }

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

    [Fact]
    public async Task Get_Uses_Only_Current_Tenant_Navigation_And_Excludes_Host_Only_Snapshots()
    {
        var tenantId = Guid.NewGuid();
        var tenant = GetRequiredService<ICurrentTenant>();
        var units = GetRequiredService<UnitOfWorkManager>();
        var dbProvider = GetRequiredService<IDbContextProvider<AbpAdminDbContext>>();
        Menu Page(Guid? owner, string path, Guid? parent = null) => new(Guid.NewGuid(), owner, parent,
            MenuTypeEnum.Menu, "租户角色", path: path, permissionName: IdentityPermissions.Roles.Default);

        var role = new IdentityRole(Guid.NewGuid(), "menu-reviewer", tenantId);
        var visible = Page(tenantId, "/custom/review");
        var markedHostOnly = Page(tenantId, "/old/host-only");
        markedHostOnly.SetProperty("TemplateHostOnly", true);
        var oldHostOnlyRoute = Page(tenantId, "/administration/modules?old=1");
        using (tenant.Change(tenantId))
        using (var seed = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true))
        {
            var db = await dbProvider.GetDbContextAsync();
            db.Roles.Add(role);
            db.Menus.AddRange(visible, markedHostOnly, Page(tenantId, "/old/child", markedHostOnly.Id),
                oldHostOnlyRoute, Page(tenantId, "/old/child2", oldHostOnlyRoute.Id));
            await seed.CompleteAsync();
        }
        using (var seed = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true))
        {
            var db = await dbProvider.GetDbContextAsync();
            db.Menus.AddRange(Page(null, "/host-review"), Page(Guid.NewGuid(), "/other-review"));
            await seed.CompleteAsync();
        }
        using (tenant.Change(tenantId))
        using (var read = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true))
        {
            var result = await GetRequiredService<IRolePermissionAppService>().GetAsync(role.Id, role.Name);
            result.Groups.SelectMany(group => group.Permissions).ShouldContain(p => p.Name == IdentityPermissions.Roles.Default);
            var item = result.MenuTree.ShouldHaveSingleItem();
            item.Id.ShouldBe(visible.Id);
            item.Visibility.RequiredPermissionName.ShouldBe(IdentityPermissions.Roles.Default);
            item.PermissionNames.ShouldBeEmpty();
            item.Children.ShouldBeEmpty();
            await read.CompleteAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rejects_A_Stale_Name_Foreign_Tenant_And_Legacy_Duplicates(bool forUpdate)
    {
        using var uow = GetRequiredService<UnitOfWorkManager>().Begin(
            new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true);
        var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        var role = new IdentityRole(Guid.NewGuid(), "quality-reviewer");
        var foreign = new IdentityRole(Guid.NewGuid(), role.Name, Guid.NewGuid());
        db.Roles.AddRange(role, foreign);
        await db.SaveChangesAsync();

        var service = GetRequiredService<IRolePermissionAppService>();
        var target = GetRequiredService<IRolePermissionTarget>();
        (await target.LockForDeletionAsync(foreign.Id)).ShouldBeNull();
        (await target.LockForDeletionAsync(role.Id)).ShouldNotBeNull().Name.ShouldBe(role.Name);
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
