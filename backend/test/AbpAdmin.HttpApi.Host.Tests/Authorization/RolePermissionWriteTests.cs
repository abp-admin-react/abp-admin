using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Controllers;
using AbpAdmin.DataScopes;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Identity;
using AbpAdmin.Menus;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Account;
using Volo.Abp.Authorization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Volo.Abp.Validation;

namespace AbpAdmin.Authorization;

public class RolePermissionWriteTests
{
    private const string ReadRoles = IdentityPermissions.Roles.Default;
    private const string ReadUsers = IdentityPermissions.Users.Default;

    [RequiresHostDatabaseFact]
    public async Task Public_registration_is_disabled_even_with_legacy_default_roles()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        var tenantId = Guid.NewGuid();
        using var tenant = services.GetRequiredService<ICurrentTenant>().Change(tenantId);
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var roles = services.GetRequiredService<IdentityRoleManager>();
        var admin = new IdentityRole(Guid.NewGuid(), "AdMiN", tenantId) { IsDefault = true, IsStatic = true };
        var reader = new IdentityRole(Guid.NewGuid(), "reader", tenantId) { IsDefault = true };
        (await roles.CreateAsync(admin)).Succeeded.ShouldBeTrue();
        (await roles.CreateAsync(reader)).Succeeded.ShouldBeTrue();
        await work.SaveChangesAsync();

        var login = "qa-" + Guid.NewGuid().ToString("N");
        var input = new RegisterDto
        {
            AppName = "MVC", UserName = login, EmailAddress = login + "@example.test", Password = $"Qa!7{Guid.NewGuid():N}"
        };
        input.SetProperty(UserNickname.PropertyName, "注册测试");
        await Should.ThrowAsync<UserFriendlyException>(() =>
            services.GetRequiredService<IAccountAppService>().RegisterAsync(input));
        var users = services.GetRequiredService<IdentityUserManager>();
        (await users.FindByNameAsync(login)).ShouldBeNull();
        var user = new Volo.Abp.Identity.IdentityUser(Guid.NewGuid(), login, input.EmailAddress, tenantId);
        (await users.CreateAsync(user)).Succeeded.ShouldBeTrue();
        await users.AddDefaultRolesAsync(user);
        await work.SaveChangesAsync();
        (await users.GetRolesAsync(user)).ShouldBe([reader.Name]);
        (await users.AddToRoleAsync(user, admin.Name)).Succeeded.ShouldBeTrue();
        (await users.GetRolesAsync(user)).ShouldContain(admin.Name);
        (await roles.GetByIdAsync(admin.Id)).IsDefault.ShouldBeTrue();
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Registration_defaults_cannot_be_enabled_even_by_an_administrator()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var accessor = services.GetRequiredService<ICurrentPrincipalAccessor>();
        var roles = services.GetRequiredService<IIdentityRoleAppService>();
        var grants = services.GetRequiredService<IPermissionDataSeeder>();
        var editor = Guid.NewGuid();
        var assigner = Guid.NewGuid();
        string[] edit = [ReadRoles, IdentityPermissions.Roles.Create, IdentityPermissions.Roles.Update];
        await grants.SeedAsync("U", editor.ToString(), edit);
        await grants.SeedAsync("U", assigner.ToString(), [.. edit, IdentityPermissions.Users.ManageRoles]);
        await work.SaveChangesAsync();

        var suffix = Guid.NewGuid().ToString("N");
        var newDefault = new IdentityRoleCreateDto { Name = "qa-default-" + suffix, IsDefault = true };
        IdentityRoleDto existing;
        using (accessor.Change(Principal(assigner)))
        {
            (await Should.ThrowAsync<BusinessException>(() => roles.CreateAsync(newDefault)))
                .Code.ShouldBe(ClientErrorCodes.Forbidden);
            existing = await roles.CreateAsync(new IdentityRoleCreateDto { Name = "qa-reader-" + suffix });
        }
        Task<IdentityRoleDto> MakeDefault() => roles.UpdateAsync(existing.Id, new IdentityRoleUpdateDto
        {
            Name = existing.Name, IsDefault = true, ConcurrencyStamp = existing.ConcurrencyStamp
        });
        using (accessor.Change(Principal(assigner)))
            (await Should.ThrowAsync<BusinessException>(() => MakeDefault())).Code.ShouldBe(ClientErrorCodes.Forbidden);
        using (accessor.Change(Principal(editor, existing.Name)))
            (await Should.ThrowAsync<BusinessException>(() => MakeDefault())).Code.ShouldBe(ClientErrorCodes.Forbidden);
        using (accessor.Change(Principal(assigner, existing.Name)))
            (await Should.ThrowAsync<BusinessException>(() => MakeDefault())).Code.ShouldBe(ClientErrorCodes.Forbidden);

        using (accessor.Change(Principal(Guid.NewGuid(), "admin")))
        {
            (await Should.ThrowAsync<BusinessException>(() => roles.CreateAsync(newDefault))).Code.ShouldBe(ClientErrorCodes.Forbidden);
            var admin = (await services.GetRequiredService<IdentityRoleManager>().FindByNameAsync("admin")).ShouldNotBeNull();
            var blocked = await Should.ThrowAsync<BusinessException>(() => roles.UpdateAsync(admin.Id,
                new IdentityRoleUpdateDto { Name = admin.Name, IsDefault = true, ConcurrencyStamp = admin.ConcurrencyStamp }));
            blocked.Code.ShouldBe(ClientErrorCodes.Forbidden);
        }
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Admin_role_permissions_are_read_only_even_for_admin_and_personal_grants_remain_independent()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var admin = (await services.GetRequiredService<IdentityUserManager>().FindByNameAsync("superadmin")).ShouldNotBeNull();
        var role = (await services.GetRequiredService<IdentityRoleManager>().FindByNameAsync("admin")).ShouldNotBeNull();
        using var editor = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(Principal(admin.Id, role.Name));
        var legacy = services.GetRequiredService<IPermissionAppService>();
        var controller = ActivatorUtilities.CreateInstance<RolePermissionController>(services);
        var rolePermissions = await legacy.GetAsync("R", role.Name);
        rolePermissions.Groups.SelectMany(group => group.Permissions).ShouldAllBe(permission => !permission.IsEditable);
        var groupName = rolePermissions.Groups.Single(group => group.Permissions.Any(p => p.Name == ReadRoles)).Name;
        var group = await legacy.GetByGroupAsync(groupName, "R", role.Name);
        group.Groups.SelectMany(item => item.Permissions)
            .ShouldContain(p => p.Name == ReadRoles && p.IsGranted && !p.IsEditable);

        foreach (var enabled in new[] { false, true })
        {
            var denied = await Should.ThrowAsync<BusinessException>(() => controller.UpdateAsync(role.Id,
                new UpdateRolePermissionsDto
                {
                    ExpectedRoleName = role.Name,
                    Permissions = [Change(ReadRoles, enabled)],
                    ExpectedPermissions = enabled ? null : [Change(ReadRoles, true)]
                }));
            denied.Code.ShouldBe(ClientErrorCodes.Forbidden);
        }
        var byName = await Should.ThrowAsync<BusinessException>(() =>
            legacy.UpdateAsync("R", role.Name, new UpdatePermissionsDto { Permissions = [Change(ReadRoles, false)] }));
        byName.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.RolePermissionIdRequired);

        var personal = ActivatorUtilities.CreateInstance<DirectUserPermissionController>(services);
        foreach (var direct in new[] { true, false })
        {
            await personal.UpdateAsync(admin.Id, new UpdatePermissionsDto { Permissions = [Change(ReadRoles, direct)] });
            var user = await legacy.GetAsync("U", admin.Id.ToString());
            var row = user.Groups.SelectMany(item => item.Permissions).Single(p => p.Name == ReadRoles);
            row.IsEditable.ShouldBeTrue();
            row.GrantedProviders.Any(p => p.ProviderName == "U").ShouldBe(direct);
            row.GrantedProviders.Any(p => p.ProviderName == "R" && p.ProviderKey == role.Name).ShouldBeTrue();
            row.IsGranted.ShouldBeTrue();
        }
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public Task Conditional_role_update_rejects_a_stale_or_unauthorized_batch_without_partial_writes() =>
        WithDepartmentMemberAsync(async (services, role, member) =>
        {
            var controller = ActivatorUtilities.CreateInstance<RolePermissionController>(services);
            var viewer = Principal(member.Id, role.Name);
            Task Save(string[] changes, string[] expected, bool add = true, bool expectedDefault = false) =>
                controller.UpdateAsync(role.Id, new UpdateRolePermissionsDto
                {
                    ExpectedRoleName = role.Name,
                    ExpectedIsDefault = expectedDefault,
                    Permissions = changes.Select(name => Change(name, add)).ToArray(),
                    ExpectedPermissions = expected.Select(name => Change(name, !add)).ToArray()
                });

            await Should.ThrowAsync<AbpValidationException>(() => Save([ReadRoles], [ReadUsers]));
            await Should.ThrowAsync<AbpValidationException>(() => Save([ReadRoles, ReadRoles], [ReadRoles, ReadRoles]));
            await Should.ThrowAsync<AbpValidationException>(() => Save([ReadRoles], [ReadRoles, ReadUsers]));
            await Should.ThrowAsync<AbpAuthorizationException>(() =>
                Save([ReadRoles, IdentityPermissions.Roles.Delete], [IdentityPermissions.Roles.Delete, ReadRoles]));
            await Should.ThrowAsync<AbpDbConcurrencyException>(() => Save([ReadRoles], [ReadRoles], expectedDefault: true));
            await AssertAccessAsync(services, viewer, false);
            await Save([ReadRoles], [ReadRoles]);
            await Should.ThrowAsync<AbpDbConcurrencyException>(() => Save([ReadUsers, ReadRoles], [ReadRoles, ReadUsers]));
            await AssertAccessAsync(services, viewer, true);
            await Save([ReadRoles], [ReadRoles], add: false);
            await AssertAccessAsync(services, viewer, false);
        });

    [RequiresHostDatabaseFact]
    public Task Direct_grants_and_department_roles_can_be_changed_independently_in_either_order() =>
        WithDepartmentMemberAsync(async (services, role, member) =>
        {
            var endpoint = services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
                .Single(e => e.RoutePattern.RawText?.TrimStart('/') == "api/identity/users/{id:guid}/direct-permissions");
            endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.ShouldBe(["PUT"]);
            endpoint.Metadata.GetMetadata<IAllowAnonymous>().ShouldBeNull();
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(item => item.Policy)
                .ShouldContain(IdentityPermissions.Users.ManagePermissions);
            var personal = ActivatorUtilities.CreateInstance<DirectUserPermissionController>(services);
            var roles = ActivatorUtilities.CreateInstance<RolePermissionController>(services);
            var grants = services.GetRequiredService<IPermissionAppService>();
            var viewer = Principal(member.Id, role.Name);
            var key = member.Id.ToString();
            Task Set(bool direct, bool add) => direct
                ? personal.UpdateAsync(member.Id, new UpdatePermissionsDto { Permissions = [Change(ReadRoles, add)] })
                : roles.UpdateAsync(role.Id, new UpdateRolePermissionsDto
                {
                    ExpectedRoleName = role.Name, Permissions = [Change(ReadRoles, add)]
                });
            async Task Verify(bool direct, bool inherited)
            {
                var state = await grants.GetAsync("U", key);
                var row = state.Groups.SelectMany(group => group.Permissions).Single(item => item.Name == ReadRoles);
                row.GrantedProviders.Any(p => p.ProviderName == "U" && p.ProviderKey == key).ShouldBe(direct);
                row.GrantedProviders.Any(p => p.ProviderName == "R").ShouldBe(inherited);
                row.IsGranted.ShouldBe(direct || inherited);
                await AssertAccessAsync(services, viewer, direct || inherited);
            }

            await Should.ThrowAsync<AbpAuthorizationException>(() => personal.UpdateAsync(member.Id, new UpdatePermissionsDto
            {
                Permissions = [Change(ReadRoles, true), Change(IdentityPermissions.Roles.Delete, true)]
            }));
            await Should.ThrowAsync<AbpValidationException>(() => personal.UpdateAsync(member.Id, new UpdatePermissionsDto
            {
                Permissions = [Change(ReadRoles, true), Change(ReadRoles, false)]
            }));
            await Verify(false, false);
            foreach (var directFirst in new[] { false, true })
            {
                await Set(directFirst, true);
                if (!directFirst)
                    await grants.UpdateAsync("U", key, new UpdatePermissionsDto { Permissions = [Change(ReadRoles, true)] });
                await Verify(directFirst, !directFirst);
                await Set(!directFirst, true);
                await Verify(true, true);
                await Set(directFirst, false);
                await Verify(!directFirst, directFirst);
                await Set(!directFirst, false);
                await Verify(false, false);
            }
        });

    [RequiresHostDatabaseFact]
    public async Task Revocation_reuses_the_tracked_grant_even_when_reads_disable_tracking()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var provider = services.GetRequiredService<Volo.Abp.PermissionManagement.Identity.UserPermissionManagementProvider>();
        var key = Guid.NewGuid().ToString();
        await provider.SetAsync(ReadRoles, key, true);
        await work.SaveChangesAsync();
        var grants = services.GetRequiredService<IPermissionGrantRepository>();
        (await grants.GetListAsync("U", key)).Count.ShouldBe(1);
        var tracking = services.GetRequiredService<IEntityChangeTrackingProvider>();
        using (tracking.Change(false))
        {
            await provider.SetAsync(ReadRoles, key, false);
            tracking.Enabled.ShouldBe(false);
            (await grants.GetListAsync("U", key)).ShouldBeEmpty();
        }
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public Task Revocation_removes_duplicate_host_rows_for_only_the_selected_source() =>
        WithDepartmentMemberAsync(async (services, role, member) =>
        {
            var key = member.Id.ToString();
            var viewer = Principal(member.Id, role.Name);
            var tenantId = Guid.NewGuid();
            var units = services.GetRequiredService<IUnitOfWorkManager>();
            var databases = services.GetRequiredService<IDbContextProvider<AbpAdminDbContext>>();
            using (var seed = units.Begin(requiresNew: true, isTransactional: true))
            {
                var db = await databases.GetDbContextAsync();
                foreach (var (provider, target) in new[] { ("R", role.Name), ("U", key) })
                {
                    db.Add(new PermissionGrant(Guid.NewGuid(), ReadRoles, provider, target));
                    db.Add(new PermissionGrant(Guid.NewGuid(), ReadRoles, provider, target));
                    db.Add(new PermissionGrant(Guid.NewGuid(), ReadRoles, provider, target, tenantId));
                }
                await seed.CompleteAsync();
            }
            async Task Verify(int inherited, int direct)
            {
                await AssertAccessAsync(services, viewer, inherited + direct > 0);
                using var read = units.Begin(requiresNew: true);
                var db = await databases.GetDbContextAsync();
                var rows = await db.Set<PermissionGrant>().IgnoreQueryFilters()
                    .Where(row => row.Name == ReadRoles && (row.ProviderKey == role.Name || row.ProviderKey == key))
                    .ToListAsync();
                rows.Count(row => row.TenantId == null && row.ProviderName == "R").ShouldBe(inherited);
                rows.Count(row => row.TenantId == null && row.ProviderName == "U").ShouldBe(direct);
                rows.Count(row => row.TenantId == tenantId).ShouldBe(2);
                await read.CompleteAsync();
            }
            var service = services.GetRequiredService<IRolePermissionAppService>();
            await Verify(2, 2);
            await service.UpdateAsync(role.Id, new UpdateRolePermissionsDto
            {
                ExpectedRoleName = role.Name, Permissions = [Change(ReadRoles, false)],
                ExpectedPermissions = [Change(ReadRoles, true)]
            });
            await Verify(0, 2);
            await service.UpdateDirectUserAsync(member.Id, new UpdatePermissionsDto { Permissions = [Change(ReadRoles, false)] });
            await Verify(0, 0);
        });

    private static UpdatePermissionDto Change(string name, bool granted) => new() { Name = name, IsGranted = granted };

    private static ClaimsPrincipal Principal(Guid id, string? role = null)
    {
        var identity = new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, id.ToString())], "Testing");
        if (role != null) identity.AddClaim(new Claim(AbpClaimTypes.Role, role));
        return new ClaimsPrincipal(identity);
    }

    private static async Task AssertAccessAsync(IServiceProvider services, ClaimsPrincipal viewer, bool granted)
    {
        static IEnumerable<MyMenuItemDto> Flatten(IEnumerable<MyMenuItemDto> items) =>
            items.SelectMany(item => Flatten(item.Children).Prepend(item));
        using var member = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(viewer);
        var checker = services.GetRequiredService<IPermissionChecker>();
        (await checker.IsGrantedAsync(ReadRoles)).ShouldBe(granted);
        (await checker.IsGrantedAsync(ReadUsers)).ShouldBeFalse();
        var menu = await services.GetRequiredService<IMyMenuAppService>().GetAsync();
        Flatten(menu.Items).Any(node => node.TemplateKey == "identity-roles").ShouldBe(granted);
        var roles = services.GetRequiredService<IIdentityRoleAppService>();
        var query = new GetIdentityRolesInput { MaxResultCount = 1 };
        if (granted) await roles.GetListAsync(query);
        else await Should.ThrowAsync<AbpAuthorizationException>(() => roles.GetListAsync(query));
    }

    private static async Task WithDepartmentMemberAsync(Func<IServiceProvider, IdentityRole, IdentityUser, Task> run)
    {
        var app = await HostTestBed.HostTask;
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var units = services.GetRequiredService<IUnitOfWorkManager>();
        var databases = services.GetRequiredService<IDbContextProvider<AbpAdminDbContext>>();
        var suffix = Guid.NewGuid().ToString("N");
        var role = new IdentityRole(Guid.NewGuid(), "qa-role-" + suffix);
        var department = new OrganizationUnit(Guid.NewGuid(), "qa-dept-" + suffix);
        department.AddRole(role.Id);
        var member = new IdentityUser(Guid.NewGuid(), "qa-" + suffix, suffix + "@test.local");
        member.AddOrganizationUnit(department.Id);
        var editorRole = new IdentityRole(Guid.NewGuid(), "qa-editor-" + suffix);
        var editorUser = new IdentityUser(Guid.NewGuid(), "editor-" + suffix, "editor-" + suffix + "@test.local");
        editorUser.AddRole(editorRole.Id);
        var editorId = editorUser.Id;
        var visible = new RoleDataScope(Guid.NewGuid(), editorRole.Name, DataScopeTypeEnum.Custom,
            purpose: DataScopePurposeEnum.Employees);
        visible.CustomOrganizationUnits.Add(new RoleDataScopeOrganizationUnit(visible.Id, department.Id));
        using (var seed = units.Begin(requiresNew: true, isTransactional: true))
        {
            var db = await databases.GetDbContextAsync();
            db.AddRange(role, member, editorUser, editorRole, visible);
            await services.GetRequiredService<OrganizationUnitManager>().CreateAsync(department);
            await services.GetRequiredService<IPermissionDataSeeder>().SeedAsync("R", editorRole.Name,
                [ReadUsers, IdentityPermissions.Users.ManagePermissions]);
            await services.GetRequiredService<IPermissionDataSeeder>().SeedAsync("U", editorId.ToString(),
                [IdentityPermissions.Roles.ManagePermissions, ReadRoles]);
            await seed.CompleteAsync();
        }
        try
        {
            using var editor = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(Principal(editorId, editorRole.Name));
            await run(services, role, member);
        }
        finally
        {
            using var cleanup = units.Begin(requiresNew: true, isTransactional: true);
            var db = await databases.GetDbContextAsync();
            var keys = new[] { role.Name, member.Id.ToString(), editorId.ToString(), editorRole.Name };
            await db.Set<PermissionGrant>().IgnoreQueryFilters().Where(g => keys.Contains(g.ProviderKey)).ExecuteDeleteAsync();
            await db.RoleDataScopes.Where(x => x.Id == visible.Id).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == member.Id || u.Id == editorId).ExecuteDeleteAsync();
            await db.OrganizationUnits.Where(u => u.Id == department.Id).ExecuteDeleteAsync();
            await db.Roles.Where(r => r.Id == role.Id || r.Id == editorRole.Id).ExecuteDeleteAsync();
            await cleanup.CompleteAsync();
        }
    }
}
