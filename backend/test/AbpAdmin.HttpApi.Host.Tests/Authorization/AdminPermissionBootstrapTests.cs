using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Biz.Template.Configuration;
using AbpAdmin.Biz.Template.Permissions;
using AbpAdmin.Collection.Permissions;
using AbpAdmin.Identity;
using AbpAdmin.Ledger.Permissions;
using AbpAdmin.Modules;
using AbpAdmin.Permissions;
using EasyAbp.Abp.SettingUi.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Roles;
using Volo.Abp.Uow;

namespace AbpAdmin.Authorization;

public class AdminPermissionBootstrapTests
{
    [RequiresHostDatabaseFact]
    public async Task Fresh_host_and_tenant_get_only_enabled_role_permissions_for_their_side()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        var contributors = services.GetRequiredService<IOptions<AbpDataSeedOptions>>().Value.Contributors;
        contributors.Count(t => t == typeof(AbpAdminPermissionDataSeedContributor)).ShouldBe(1);
        contributors.ShouldNotContain(typeof(IdentityDataSeedContributor));
        contributors.ShouldNotContain(typeof(PermissionDataSeedContributor));
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var accounts = services.GetRequiredService<IdentityUserManager>();
        var registry = services.GetRequiredService<EmployeeRegistry>();
        (await accounts.FindByNameAsync("admin")).ShouldBeNull();
        var root = (await accounts.FindByNameAsync("superadmin")).ShouldNotBeNull();
        root.UserName.ShouldBe("superadmin");
        (await registry.IsBuiltInAsync(root.Id)).ShouldBeTrue();
        var grants = services.GetRequiredService<IPermissionGrantRepository>();
        var host = (await grants.GetListAsync("R", AbpRoleConsts.AdminRoleName)).Select(g => g.Name).ToArray();
        host.Distinct().Count().ShouldBe(host.Length);
        host.ShouldContain(DeploymentModulePermissions.Update);
        host.ShouldContain(SettingUiPermissions.ShowSettingPage);
        host.ShouldContain(AbpAdminPermissions.SettingUi.Update);
        host.ShouldNotContain(CollectionPermissions.BalanceAdjustments.ApproveOwn);
        host.ShouldNotContain(FinancePermissions.Adjust.ApproveOwn);
        host.ShouldContain(FinancePermissions.Adjust.Approve);
        host.ShouldContain(CollectionPermissions.Payments.Reconcile);
        var definitions = await services.GetRequiredService<IPermissionDefinitionManager>().GetPermissionsAsync();
        host.ShouldBe(definitions.Where(p => p.IsGrantedToAdminByDefault(MultiTenancySides.Host))
            .Select(p => p.Name).ToArray(), ignoreOrder: true);
        var sampleEnabled = services.GetRequiredService<IOptions<BizTemplateOptions>>().Value.EnableClientErrorSample;
        host.Contains(BizTemplatePermissions.ClientErrorSample.Default).ShouldBe(sampleEnabled);

        var tenantId = Guid.NewGuid();
        var seed = services.GetRequiredService<AbpAdminPermissionDataSeedContributor>();
        await seed.SeedAsync(new DataSeedContext(tenantId));
        await work.SaveChangesAsync();
        using (services.GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            var local = (await accounts.FindByNameAsync("admin")).ShouldNotBeNull();
            local.TenantId.ShouldBe(tenantId);
            (await registry.IsBuiltInAsync(local.Id)).ShouldBeTrue();
            (await accounts.FindByNameAsync("superadmin")).ShouldBeNull();
            var tenant = await grants.GetListAsync("R", AbpRoleConsts.AdminRoleName);
            var names = tenant.Select(g => g.Name).ToArray();
            names.ShouldContain(IdentityPermissions.Roles.ManagePermissions);
            names.ShouldContain(FinancePermissions.Scope.All);
            names.ShouldContain(FinancePermissions.Adjust.Create);
            names.ShouldNotContain(FinancePermissions.Adjust.ApproveOwn);
            names.ShouldBe(definitions.Where(p => p.IsGrantedToAdminByDefault(MultiTenancySides.Tenant))
                .Select(p => p.Name).ToArray(), ignoreOrder: true);
            names.ShouldNotContain(DeploymentModulePermissions.Update);
            names.ShouldContain(SettingUiPermissions.ShowSettingPage);
            names.ShouldContain(AbpAdminPermissions.SettingUi.Update);
            names.ShouldNotContain(CollectionPermissions.Payments.Reconcile);
            names.Contains(BizTemplatePermissions.ClientErrorSample.Default).ShouldBe(sampleEnabled);
            await grants.DeleteManyAsync(tenant, autoSave: true);
            await seed.SeedAsync(new DataSeedContext(tenantId));
            var restored = await grants.GetListAsync("R", AbpRoleConsts.AdminRoleName);
            restored.Select(g => g.Name).ShouldBe(names, ignoreOrder: true);

            await services.GetRequiredService<IPermissionDataSeeder>().SeedAsync("R", AbpRoleConsts.AdminRoleName,
                [FinancePermissions.Adjust.ApproveOwn], tenantId);
            await work.SaveChangesAsync();
            await seed.SeedAsync(new DataSeedContext(tenantId));
            var repeated = await grants.GetListAsync("R", AbpRoleConsts.AdminRoleName);
            repeated.Select(g => g.Name).ShouldBe(names.Append(FinancePermissions.Adjust.ApproveOwn), ignoreOrder: true);
            restored.Select(g => g.Id).Except(repeated.Select(g => g.Id)).ShouldBeEmpty();
        }
        (await grants.GetListAsync("R", AbpRoleConsts.AdminRoleName)).Count.ShouldBe(host.Length);
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Same_named_non_static_role_does_not_receive_admin_permissions_or_an_account()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        var tenantId = Guid.NewGuid();
        using var tenant = services.GetRequiredService<ICurrentTenant>().Change(tenantId);
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var roles = services.GetRequiredService<IdentityRoleManager>();
        (await roles.CreateAsync(new IdentityRole(Guid.NewGuid(), AbpRoleConsts.AdminRoleName, tenantId))).Succeeded.ShouldBeTrue();
        await work.SaveChangesAsync();
        await services.GetRequiredService<AbpAdminPermissionDataSeedContributor>().SeedAsync(new DataSeedContext(tenantId));
        await work.SaveChangesAsync();
        (await services.GetRequiredService<IdentityUserManager>().FindByNameAsync("admin")).ShouldBeNull();
        (await services.GetRequiredService<IPermissionGrantRepository>().GetListAsync("R", AbpRoleConsts.AdminRoleName)).ShouldBeEmpty();
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Existing_same_named_user_cannot_be_promoted_when_the_builtin_role_is_missing()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        var tenantId = Guid.NewGuid();
        using var tenant = services.GetRequiredService<ICurrentTenant>().Change(tenantId);
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var users = services.GetRequiredService<IdentityUserManager>();
        var existing = new IdentityUser(Guid.NewGuid(), "admin", "unprivileged@example.com", tenantId);
        (await users.CreateAsync(existing)).Succeeded.ShouldBeTrue();
        await work.SaveChangesAsync();
        var seed = services.GetRequiredService<AbpAdminPermissionDataSeedContributor>();
        await Should.ThrowAsync<InvalidOperationException>(() => seed.SeedAsync(new DataSeedContext(tenantId)));
        (await users.GetRolesAsync(existing)).ShouldBeEmpty();
        (await services.GetRequiredService<IdentityRoleManager>().FindByNameAsync("admin")).ShouldBeNull();
        (await services.GetRequiredService<IPermissionGrantRepository>().GetListAsync("R", "admin")).ShouldBeEmpty();
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Grant_failure_rolls_back_new_account_and_role_even_under_a_nontransactional_seed()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        var tenantId = Guid.NewGuid();
        using var tenant = services.GetRequiredService<ICurrentTenant>().Change(tenantId);
        var grants = Substitute.For<IPermissionDataSeeder>();
        var error = new InvalidOperationException("Grant storage unavailable");
        grants.SeedAsync("R", "admin", Arg.Any<IEnumerable<string>>(), tenantId)
            .Returns(Task.FromException(error));
        var bootstrap = ActivatorUtilities.CreateInstance<AbpAdminPermissionDataSeedContributor>(services, grants);
        var units = services.GetRequiredService<IUnitOfWorkManager>();
        using (var outer = units.Begin(requiresNew: true, isTransactional: false))
        {
            (await Should.ThrowAsync<InvalidOperationException>(() => bootstrap.SeedAsync(new DataSeedContext(tenantId))))
                .ShouldBeSameAs(error);
            await outer.CompleteAsync();
        }
        using var read = units.Begin(requiresNew: true, isTransactional: true);
        (await services.GetRequiredService<IdentityUserManager>().FindByNameAsync("admin")).ShouldBeNull();
        (await services.GetRequiredService<IdentityRoleManager>().FindByNameAsync("admin")).ShouldBeNull();
        await read.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Orphaned_host_only_grant_cannot_flow_into_a_new_tenant_role()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        var tenantId = Guid.NewGuid();
        using var tenant = services.GetRequiredService<ICurrentTenant>().Change(tenantId);
        var units = services.GetRequiredService<IUnitOfWorkManager>();
        using (var setup = units.Begin(requiresNew: true, isTransactional: true))
        {
            await services.GetRequiredService<IPermissionDataSeeder>().SeedAsync("R", AbpRoleConsts.AdminRoleName,
                [DeploymentModulePermissions.Update], tenantId);
            await setup.CompleteAsync();
        }

        var seed = services.GetRequiredService<AbpAdminPermissionDataSeedContributor>();
        await Should.ThrowAsync<InvalidOperationException>(() => seed.SeedAsync(new DataSeedContext(tenantId)));
        using var read = units.Begin(requiresNew: true, isTransactional: true);
        (await services.GetRequiredService<IdentityUserManager>().FindByNameAsync("admin")).ShouldBeNull();
        (await services.GetRequiredService<IdentityRoleManager>().FindByNameAsync("admin")).ShouldBeNull();
        var grants = services.GetRequiredService<IPermissionGrantRepository>();
        var retained = await grants.GetListAsync("R", AbpRoleConsts.AdminRoleName);
        retained.Select(g => g.Name).ShouldBe([DeploymentModulePermissions.Update]);
        await grants.DeleteManyAsync(retained);
        await read.CompleteAsync();
    }
}
