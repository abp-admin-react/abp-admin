using System;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using AbpAdmin.Account;
using AbpAdmin.DataScopes;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Grids;
using AbpAdmin.Identity;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Authorization;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Volo.Abp.Validation;
using Fields = AbpAdmin.Permissions.AbpAdminPermissions.Identity.Users;

namespace AbpAdmin.Authorization;

public class EmployeeDirectoryEndpointTests
{
    [RequiresHostDatabaseFact]
    public Task All_employee_read_does_not_extend_a_departments_contact_security_or_write_grants() =>
        WithDirectoryAsync(async fixture =>
        {
            var services = fixture.Services;
            var broad = new IdentityRole(Guid.NewGuid(), $"all-{Guid.NewGuid():N}");
            var local = new IdentityRole(Guid.NewGuid(), $"team-{Guid.NewGuid():N}");
            var actor = new IdentityUser(Guid.NewGuid(), broad.Name, broad.Name + "@test.com");
            actor.AddRole(broad.Id);
            actor.AddRole(local.Id);
            actor.AddOrganizationUnit(fixture.VisibleUnit.Id);
            fixture.Db.AddRange(broad, local, actor,
                new RoleDataScope(Guid.NewGuid(), broad.Name, DataScopeTypeEnum.All, purpose: DataScopePurposeEnum.Employees),
                new RoleDataScope(Guid.NewGuid(), local.Name, DataScopeTypeEnum.CurrentOu, purpose: DataScopePurposeEnum.Employees));
            var grants = services.GetRequiredService<IPermissionDataSeeder>();
            await grants.SeedAsync("R", broad.Name, [IdentityPermissions.Users.Default, IdentityPermissions.Roles.Default,
                AbpAdminPermissions.OrganizationUnits.Default]);
            await grants.SeedAsync("R", local.Name, [IdentityPermissions.Users.Default, Fields.ViewContact, Fields.ViewSecurity,
                IdentityPermissions.Users.Update, Fields.Export, AbpAdminPermissions.OrganizationUnits.ManageMembers]);
            await services.GetRequiredService<IUnitOfWorkManager>().Current!.SaveChangesAsync();
            using var login = fixture.SignIn(actor, false, local.Name, broad.Name);
            var search = services.GetRequiredService<IIdentityUserSearchAppService>();
            var users = services.GetRequiredService<IIdentityUserAppService>();
            var inside = fixture.Visible;
            var outside = fixture.Hidden;
            var results = await search.QueryAsync(new() { MaxResultCount = 100, Keyword = outside.UserName });
            var row = results.Items.Single(x => x.Id == outside.Id);
            row.CanViewContact.ShouldBeFalse();
            row.CanViewSecurity.ShouldBeFalse();
            row.CanManageDepartments.ShouldBeFalse();
            row.CanUpdate.ShouldBeFalse();
            row.CanExport.ShouldBeFalse();
            row.Email.ShouldNotBe(outside.Email);
            var roles = services.GetRequiredService<IRoleUserAdminAppService>();
            var units = services.GetRequiredService<IOrganizationUnitAppService>();
            (await roles.QueryAsync(fixture.Job.Id, new() { Keyword = outside.Email })).TotalCount.ShouldBe(0);
            (await units.QueryMembersAsync(fixture.Shared.Id, new() { Keyword = outside.Email })).TotalCount.ShouldBe(0);
            (await roles.QueryAsync(fixture.Job.Id, new() { Keyword = outside.UserName })).Items
                .ShouldHaveSingleItem().Email.ShouldNotBe(outside.Email);
            (await units.QueryMembersAsync(fixture.Shared.Id, new() { Keyword = outside.UserName })).Items
                .ShouldHaveSingleItem().Email.ShouldNotBe(outside.Email);
            var peer = (await search.QueryAsync(new() { Keyword = inside.Email })).Items.ShouldHaveSingleItem();
            peer.CanViewContact.ShouldBeTrue();
            peer.CanViewSecurity.ShouldBeTrue();
            peer.CanManageDepartments.ShouldBeTrue();
            peer.CanUpdate.ShouldBeTrue();
            peer.CanExport.ShouldBeTrue();
            peer.Email.ShouldBe(inside.Email);
            row.AccessFailedCount.ShouldBeNull();
            (await search.QueryAsync(new() { Keyword = outside.Email })).TotalCount.ShouldBe(0);
            (await users.FindByEmailAsync(outside.Email)).ShouldBeNull();
            (await users.GetAsync(outside.Id)).Email.ShouldNotBe(outside.Email);
            (await users.FindByEmailAsync(inside.Email)).ShouldNotBeNull();
            await Should.ThrowAsync<AbpAuthorizationException>(() => units.RemoveMemberAsync(fixture.Shared.Id, outside.Id));
            await Should.ThrowAsync<AbpAuthorizationException>(() =>
                units.AddMembersAsync(fixture.Other.Id, [inside.Id, outside.Id]));
            (await units.QueryMembersAsync(fixture.Other.Id, new())).TotalCount.ShouldBe(0);

            var before = await users.GetAsync(outside.Id);
            var context = services.GetRequiredService<IHttpContextAccessor>();
            var previous = context.HttpContext;
            try
            {
                context.HttpContext = new DefaultHttpContext
                {
                    RequestServices = services,
                    User = services.GetRequiredService<ICurrentPrincipalAccessor>().Principal
                };
                var options = services.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
                var allowed = JsonSerializer.SerializeToElement(await users.GetAsync(inside.Id), options);
                allowed.GetProperty("email").GetString().ShouldBe(inside.Email);
                allowed.GetProperty("emailConfirmed").GetBoolean().ShouldBeTrue();
                var denied = JsonSerializer.SerializeToElement(before, options);
                denied.GetRawText().ShouldNotContain(outside.Email);
                denied.TryGetProperty("emailConfirmed", out _).ShouldBeFalse();
                denied.TryGetProperty("accessFailedCount", out _).ShouldBeFalse();
                var lookup = fixture.LegacyLookup;
                var found = JsonSerializer.SerializeToElement(await lookup.FindByIdAsync(inside.Id), options);
                found.GetProperty("emailConfirmed").GetBoolean().ShouldBeTrue();
                var other = JsonSerializer.SerializeToElement(await lookup.FindByIdAsync(outside.Id), options);
                other.TryGetProperty("emailConfirmed", out _).ShouldBeFalse();
            }
            finally
            {
                context.HttpContext = previous;
            }
            await Should.ThrowAsync<AbpAuthorizationException>(() => users.UpdateAsync(outside.Id, new()
            {
                Email = outside.Email, UserName = outside.UserName, Name = "Blocked",
                ConcurrencyStamp = before.ConcurrencyStamp, IsActive = true
            }));
            (await fixture.Db.Users.AsNoTracking().SingleAsync(x => x.Id == outside.Id)).Name.ShouldNotBe("Blocked");
            await services.GetRequiredService<IdentityUserManager>().SetOrganizationUnitsAsync(inside.Id, [fixture.Other.Id]);
            await fixture.Db.SaveChangesAsync();
            (await users.GetAsync(inside.Id)).Email.ShouldNotBe(inside.Email);
            (await search.QueryAsync(new() { Keyword = inside.Email })).TotalCount.ShouldBe(0);
            (await search.QueryAsync(new() { Keyword = inside.PhoneNumber })).TotalCount.ShouldBe(0);
            var transferred = (await search.QueryAsync(new() { Keyword = inside.Name })).Items.Single(x => x.Id == inside.Id);
            transferred.CanManageDepartments.ShouldBeFalse();
            transferred.CanUpdate.ShouldBeFalse();
            transferred.CanExport.ShouldBeFalse();
            transferred.CanViewContact.ShouldBeFalse();
            transferred.CanViewSecurity.ShouldBeFalse();
        });

    [RequiresHostDatabaseFact]
    public Task A_delegated_editor_cannot_expand_department_contact_access_via_either_role_setting() =>
        WithDirectoryAsync(async fixture =>
        {
            var services = fixture.Services;
            var actor = fixture.Contact;
            var local = fixture.Db.Roles.Local.Single(r => r.Id == actor.Roles.Single().RoleId);
            var broad = new IdentityRole(Guid.NewGuid(), $"broad-{Guid.NewGuid():N}");
            actor.AddRole(broad.Id);
            fixture.Db.AddRange(broad, new RoleDataScope(Guid.NewGuid(), broad.Name, DataScopeTypeEnum.All,
                purpose: DataScopePurposeEnum.Employees));
            var dormant = fixture.Job;
            fixture.Db.Add(new RoleDataScope(Guid.NewGuid(), dormant.Name, DataScopeTypeEnum.All,
                purpose: DataScopePurposeEnum.Employees));
            var grants = services.GetRequiredService<IPermissionDataSeeder>();
            await grants.SeedAsync("R", dormant.Name, [Fields.ViewContact]);
            await grants.SeedAsync("R", broad.Name, [IdentityPermissions.Users.Default, IdentityPermissions.Roles.ManagePermissions,
                AbpAdminPermissions.DataScopes.Manage]);
            await services.GetRequiredService<IUnitOfWorkManager>().Current!.SaveChangesAsync();
            using var login = fixture.SignIn(actor);
            var scopes = services.GetRequiredService<IRoleDataScopeAppService>();
            var roles = services.GetRequiredService<IRolePermissionAppService>();
            var range = await scopes.GetByRoleNameAsync(local.Name, DataScopePurposeEnum.Employees);
            var escalation = await Should.ThrowAsync<BusinessException>(() => scopes.UpdateAsync(range.Id, new()
            {
                RoleName = local.Name, Purpose = DataScopePurposeEnum.Employees, ScopeType = DataScopeTypeEnum.All
            }));
            escalation.Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeEscalation);
            var denied = await Should.ThrowAsync<BusinessException>(() => roles.UpdateAsync(broad.Id, new()
            {
                ExpectedRoleName = broad.Name, Permissions = [new() { Name = Fields.ViewContact, IsGranted = true }]
            }));
            denied.Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeEscalation);

            var activate = new UpdateRolePermissionsDto
            {
                ExpectedRoleName = dormant.Name, Permissions = [new() { Name = IdentityPermissions.Users.Default, IsGranted = true }]
            };
            (await Should.ThrowAsync<BusinessException>(() => roles.UpdateAsync(dormant.Id, activate)))
                .Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeEscalation);
            activate.Permissions = [.. activate.Permissions, new() { Name = Fields.ViewContact, IsGranted = false }];
            await roles.UpdateAsync(dormant.Id, activate);
            await services.GetRequiredService<IUnitOfWorkManager>().Current!.SaveChangesAsync();
            var rows = await fixture.Db.Set<PermissionGrant>().Where(x => x.ProviderName == "R" && x.ProviderKey == dormant.Name)
                .Select(x => x.Name).ToListAsync();
            rows.ShouldHaveSingleItem().ShouldBe(IdentityPermissions.Users.Default);
        });

    [RequiresHostDatabaseFact]
    public Task Personal_grants_only_contribute_self_even_when_a_role_reads_everyone() =>
        WithDirectoryAsync(async fixture =>
        {
            var services = fixture.Services;
            var reader = new IdentityRole(Guid.NewGuid(), $"reader-{Guid.NewGuid():N}");
            var actor = new IdentityUser(Guid.NewGuid(), reader.Name, reader.Name + "@example.test");
            actor.AddRole(reader.Id);
            fixture.Db.AddRange(reader, actor, new RoleDataScope(Guid.NewGuid(), reader.Name,
                DataScopeTypeEnum.All, purpose: DataScopePurposeEnum.Employees));
            var grants = services.GetRequiredService<IPermissionDataSeeder>();
            await grants.SeedAsync("R", reader.Name, [IdentityPermissions.Users.Default]);
            await grants.SeedAsync("U", actor.Id.ToString(), [Fields.ViewContact, Fields.ViewSecurity, Fields.Export,
                IdentityPermissions.Users.Update, IdentityPermissions.Users.ManageRoles, IdentityPermissions.Users.Delete,
                Fields.ManageAccess, IdentityPermissions.Users.ManagePermissions]);
            await services.GetRequiredService<IUnitOfWorkManager>().Current!.SaveChangesAsync();
            using var login = fixture.SignIn(actor);
            var search = services.GetRequiredService<IIdentityUserSearchAppService>();
            var users = services.GetRequiredService<IIdentityUserAppService>();
            var own = (await search.QueryAsync(new() { Keyword = actor.Email })).Items.ShouldHaveSingleItem();
            own.Email.ShouldBe(actor.Email);
            own.CanViewContact.ShouldBeTrue();
            own.CanViewSecurity.ShouldBeTrue();
            own.CanUpdate.ShouldBeTrue();
            own.CanExport.ShouldBeTrue();
            var target = fixture.Visible;
            var other = (await search.QueryAsync(new() { Keyword = target.Name })).Items.Single(x => x.Id == target.Id);
            other.Email.ShouldNotBe(target.Email);
            other.CanViewContact.ShouldBeFalse();
            other.CanViewSecurity.ShouldBeFalse();
            other.CanUpdate.ShouldBeFalse();
            other.CanManageRoles.ShouldBeFalse();
            other.CanManageAccess.ShouldBeFalse();
            other.CanManagePermissions.ShouldBeFalse();
            other.CanDelete.ShouldBeFalse();
            other.CanExport.ShouldBeFalse();
            (await users.FindByEmailAsync(target.Email)).ShouldBeNull();
            (await search.QueryAsync(new() { Keyword = target.PhoneNumber })).TotalCount.ShouldBe(0);
            await Should.ThrowAsync<AbpAuthorizationException>(() => users.DeleteAsync(target.Id));
            await Should.ThrowAsync<AbpAuthorizationException>(() => users.UpdateRolesAsync(target.Id, new() { RoleNames = [] }));
            await Should.ThrowAsync<AbpAuthorizationException>(() =>
                services.GetRequiredService<IEmployeeAccessAppService>().UpdateAsync(target.Id, new() { Enabled = true }));

            var personal = services.GetRequiredService<IPermissionAppService>();
            await Should.ThrowAsync<AbpAuthorizationException>(() => personal.GetAsync("U", target.Id.ToString()));
            await Should.ThrowAsync<AbpAuthorizationException>(() => personal.UpdateAsync("U", target.Id.ToString(),
                new UpdatePermissionsDto { Permissions = [new() { Name = Fields.ViewContact, IsGranted = true }] }));
            var direct = ActivatorUtilities.CreateInstance<AbpAdmin.Controllers.DirectUserPermissionController>(services);
            await Should.ThrowAsync<AbpAuthorizationException>(() => direct.UpdateAsync(target.Id,
                new UpdatePermissionsDto { Permissions = [new() { Name = Fields.ViewContact, IsGranted = true }] }));

            (await services.GetRequiredService<IdentityUserManager>().RemoveFromRoleAsync(actor, reader.Name))
                .Succeeded.ShouldBeTrue();
            await fixture.Db.SaveChangesAsync();
            (await search.QueryAsync(new())).TotalCount.ShouldBe(0);
            (await users.FindByIdAsync(actor.Id)).ShouldBeNull();
        });

    [RequiresHostDatabaseFact]
    public Task Native_lists_lookup_and_memberships_have_the_same_rows_filters_and_sorting() =>
        WithDirectoryAsync(async fixture =>
        {
            var services = fixture.Services;
            var routes = services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
                .Select(e => e.RoutePattern.RawText?.TrimStart('/')).ToList();
            routes.ShouldContain("api/identity/users/lookup/search");
            routes.ShouldNotContain(path => path != null && path.StartsWith("integration-api/identity/users"));

            var users = services.GetRequiredService<IIdentityUserAppService>();
            var roles = services.GetRequiredService<IRoleUserAdminAppService>();
            var units = services.GetRequiredService<IOrganizationUnitAppService>();
            var lookup = fixture.LegacyLookup;
            var target = fixture.Visible;
            var roleId = fixture.Job.Id;
            var unitId = fixture.Shared.Id;
            var email = target.Email;
            var options = services.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
            var page = await users.GetListAsync(new() { Sorting = "UserName DESC, CreationTime" });
            page.TotalCount.ShouldBe(1);
            page.Items.ShouldHaveSingleItem().Id.ShouldBe(target.Id);
            page.Items[0].UserName.ShouldBeEmpty();
            (await users.GetAsync(target.Id)).UserName.ShouldBeEmpty();
            (await users.FindByUsernameAsync(email)).ShouldBeNull();
            (await users.FindByUsernameAsync(fixture.Hidden.UserName)).ShouldBeNull();
            await Should.ThrowAsync<AbpAuthorizationException>(() => users.FindByEmailAsync(email));
            (await users.GetListAsync(new() { Filter = email })).TotalCount.ShouldBe(0);
            (await users.GetListAsync(new() { Filter = target.PhoneNumber })).TotalCount.ShouldBe(0);
            (await users.GetListAsync(new() { Filter = target.Name })).TotalCount.ShouldBe(1);
            foreach (var field in new[] { "Email", "PhoneNumber", "EmailConfirmed", "LockoutEnd", "AccessFailedCount" })
                await Should.ThrowAsync<AbpValidationException>(() => users.GetListAsync(new() { Sorting = field }));

            (await lookup.GetCountAsync(new())).ShouldBe(1);
            (await lookup.GetCountAsync(new() { Filter = email })).ShouldBe(0);
            (await lookup.SearchAsync(new() { Filter = target.PhoneNumber })).Items.ShouldBeEmpty();
            (await lookup.FindByIdAsync(fixture.Hidden.Id)).ShouldBeNull();
            (await lookup.FindByUserNameAsync(email)).ShouldBeNull();
            var match = (await lookup.SearchAsync(new())).Items.ShouldHaveSingleItem();
            match.Id.ShouldBe(target.Id);
            match.UserName.ShouldBeEmpty();

            var roleMember = (await roles.GetListAsync(roleId, new() { Sorting = "UserName" })).Items.ShouldHaveSingleItem();
            roleMember.Id.ShouldBe(target.Id);
            roleMember.LockoutEnd.ShouldBeNull();
            roleMember.UserName.ShouldBeEmpty();
            (await roles.QueryAsync(roleId, new() { Keyword = email })).TotalCount.ShouldBe(0);
            var usage = await roles.QueryUsageAsync(roleId, new() { Keyword = fixture.Hidden.UserName });
            usage.TotalCount.ShouldBe(0);
            usage.DirectCount.ShouldBe(1);
            usage.HolderCount.ShouldBe(1);
            var unitMember = (await units.GetMembersAsync(unitId, new())).Items.ShouldHaveSingleItem();
            unitMember.Id.ShouldBe(target.Id);
            unitMember.UserName.ShouldBeEmpty();
            (await units.QueryMembersAsync(unitId, new() { Keyword = email })).TotalCount.ShouldBe(0);
            var forbidden = new PagedAndSortedResultRequestDto { Sorting = "Email desc" };
            await Should.ThrowAsync<AbpValidationException>(() => roles.GetListAsync(roleId, forbidden));
            await Should.ThrowAsync<AbpValidationException>(() => units.GetMembersAsync(unitId, forbidden));

            foreach (var row in new object[] { page.Items[0], match, roleMember, unitMember })
            {
                var json = JsonSerializer.SerializeToElement(row, options);
                json.GetProperty("email").GetString().ShouldBe("v****@example.test");
                json.GetRawText().ShouldNotContain(target.PhoneNumber!);
                json.TryGetProperty("emailConfirmed", out _).ShouldBeFalse();
                json.TryGetProperty("phoneNumberConfirmed", out _).ShouldBeFalse();
                json.TryGetProperty("lockoutEnabled", out _).ShouldBeFalse();
                json.TryGetProperty("accessFailedCount", out _).ShouldBeFalse();
            }

            using (fixture.SignIn(fixture.Contact))
            {
                (await users.FindByEmailAsync(email)).ShouldNotBeNull().Id.ShouldBe(target.Id);
                (await users.FindByEmailAsync(fixture.Hidden.Email)).ShouldBeNull();
                (await users.GetListAsync(new() { Filter = email, Sorting = "Email" })).Items.ShouldHaveSingleItem()
                    .UserName.ShouldBe(email);
                (await roles.QueryAsync(roleId, new() { Keyword = email })).Items.ShouldHaveSingleItem().LockoutEnd.ShouldBeNull();
                (await units.QueryMembersAsync(unitId, new() { Keyword = email })).Items.ShouldHaveSingleItem().UserName.ShouldBe(email);
                await Should.ThrowAsync<AbpValidationException>(() => users.GetListAsync(new() { Sorting = "EmailConfirmed" }));
            }
            using (fixture.SignIn(fixture.Auditor))
            {
                (await users.GetListAsync(new() { Sorting = "EmailConfirmed" })).Items.ShouldHaveSingleItem().UserName.ShouldBeEmpty();
                (await users.GetListAsync(new() { Filter = email })).TotalCount.ShouldBe(0);
                (await roles.GetListAsync(roleId, new() { Sorting = "LockoutEnd" })).Items.ShouldHaveSingleItem()
                    .LockoutEnd.ShouldNotBeNull();
            }
            using (fixture.SignIn(fixture.NoDirectory, false))
            {
                await Should.ThrowAsync<AbpAuthorizationException>(() => users.GetListAsync(new()));
                await Should.ThrowAsync<AbpAuthorizationException>(() => lookup.GetCountAsync(new()));
                await Should.ThrowAsync<AbpAuthorizationException>(() => units.GetMembersAsync(unitId, new()));
                await Should.ThrowAsync<AbpAuthorizationException>(() => roles.QueryAsync(roleId, new()));
            }
        });

    [RequiresHostDatabaseFact]
    public Task Id_operations_reject_hidden_users_and_masked_edits_preserve_credentials() =>
        WithDirectoryAsync(async fixture =>
        {
            var services = fixture.Services;
            var users = services.GetRequiredService<IIdentityUserAppService>();
            var units = services.GetRequiredService<IOrganizationUnitAppService>();
            var profiles = services.GetRequiredService<IEmployeeProfileAppService>();
            var hidden = fixture.Hidden.Id;
            (await users.FindByIdAsync(hidden)).ShouldBeNull();
            await Should.ThrowAsync<AbpAuthorizationException>(() => users.GetAsync(hidden));
            await Should.ThrowAsync<AbpAuthorizationException>(() => users.GetRolesAsync(hidden));
            await Should.ThrowAsync<AbpAuthorizationException>(() => users.UpdateRolesAsync(hidden, new() { RoleNames = [] }));
            await Should.ThrowAsync<AbpAuthorizationException>(() => users.DeleteAsync(hidden));
            await Should.ThrowAsync<AbpAuthorizationException>(() => profiles.GetDepartmentsAsync(hidden));
            await Should.ThrowAsync<AbpAuthorizationException>(() =>
                services.GetRequiredService<IIdentityClaimAppService>().GetUserClaimsAsync(hidden));
            await Should.ThrowAsync<AbpAuthorizationException>(() =>
                services.GetRequiredService<IPermissionAppService>().GetAsync("U", hidden.ToString()));
            await Should.ThrowAsync<AbpAuthorizationException>(() =>
                services.GetRequiredService<IEmployeeAccessAppService>().UpdateAsync(hidden, new() { Enabled = true }));
            await Should.ThrowAsync<AbpAuthorizationException>(() =>
                services.GetRequiredService<IIdentityUserDelegationAppService>().DelegateAsync(new()
                {
                    TargetUserId = hidden, StartTime = DateTime.UtcNow, EndTime = DateTime.UtcNow.AddDays(1)
                }));
            (await Should.ThrowAsync<BusinessException>(() =>
                services.GetRequiredService<ImpersonationManager>().CreateUserImpersonationAsync(hidden)))
                .Code.ShouldBe(AbpAdminDomainErrorCodes.Account.ImpersonationTargetUserNotFound);
            await Should.ThrowAsync<AbpAuthorizationException>(() => units.RemoveMemberAsync(fixture.Shared.Id, hidden));
            await Should.ThrowAsync<AbpAuthorizationException>(() =>
                units.AddMembersAsync(fixture.Other.Id, [fixture.Visible.Id, hidden]));
            await fixture.Db.SaveChangesAsync();
            (await units.QueryMembersAsync(fixture.Other.Id, new())).TotalCount.ShouldBe(0);

            var id = fixture.Visible.Id;
            var mailbox = fixture.Visible.Email;
            var original = await users.GetAsync(id);
            original.Email.ShouldNotBe(mailbox);
            var update = new IdentityUserUpdateDto
            {
                UserName = id.ToString(), Email = "v****@example.test", PhoneNumber = "15500000000",
                LockoutEnabled = false, ConcurrencyStamp = original.ConcurrencyStamp, Name = "已修改",
                IsActive = true, Password = "Forbidden123!"
            };
            await Should.ThrowAsync<AbpAuthorizationException>(() => users.UpdateAsync(id, update));
            update.Password = null;
            await Should.ThrowAsync<AbpAuthorizationException>(() => users.UpdateAsync(hidden, update));
            (await users.UpdateAsync(id, update)).UserName.ShouldBeEmpty();
            update.Email.ShouldBe("v****@example.test");
            var stored = await fixture.Db.Users.AsNoTracking().SingleAsync(u => u.Id == id);
            stored.Name.ShouldBe("已修改");
            stored.UserName.ShouldBe(mailbox);
            stored.Email.ShouldBe(mailbox);
            stored.PhoneNumber.ShouldBe("13700008888");
            stored.LockoutEnabled.ShouldBeTrue();
            stored.EmailConfirmed.ShouldBeTrue();

            var created = await profiles.CreateAsync(new CreateUserWithNicknameDto
            {
                Nickname = "临时调岗", Email = $"move-{Guid.NewGuid():N}@example.test",
                Password = "Demo.1q2w3E*", OrganizationUnitIds = [fixture.VisibleUnit.Id]
            });
            await fixture.Db.SaveChangesAsync();
            var beforeMove = await users.GetAsync(created.Id);
            await profiles.UpdateAsync(created.Id, new()
            {
                UserName = beforeMove.UserName, Email = "m****@example.test", IsActive = true,
                ConcurrencyStamp = beforeMove.ConcurrencyStamp, ExpectedOrganizationUnitIds = [fixture.VisibleUnit.Id],
                OrganizationUnitIds = [fixture.Other.Id]
            });
            await fixture.Db.SaveChangesAsync();
            (await users.FindByIdAsync(created.Id)).ShouldBeNull();
            var memberships = await services.GetRequiredService<IIdentityUserRepository>().GetOrganizationUnitsAsync(created.Id);
            memberships.ShouldHaveSingleItem().Id.ShouldBe(fixture.Other.Id);
        });

    [RequiresHostDatabaseFact]
    public Task Membership_discloses_only_the_visible_counterpart_even_when_their_display_name_is_null() =>
        WithDirectoryAsync(async fixture =>
        {
            var services = fixture.Services;
            var directory = services.GetRequiredService<IMemberDirectoryAppService>();
            var registry = services.GetRequiredService<EmployeeRegistry>();
            foreach (var user in new[] { fixture.Visible, fixture.Hidden })
            {
                var id = Guid.NewGuid();
                var version = Guid.NewGuid();
                var email = $"{id:N}@example.test";
                await fixture.Db.Database.ExecuteSqlAsync($"""
                    INSERT INTO "AppMembers" ("Id","TenantId","Email","NormalizedEmail","Nickname","IsEnabled","CreationTime","Version")
                    VALUES ({id},NULL,{email},{email.ToUpperInvariant()},'member',true,now(),{version})
                    """);
                await registry.EnrollAsync(user.Id);
                var access = await fixture.Db.EmployeeAccess.SingleAsync(e => e.Id == user.Id);
                access.Link(await fixture.Db.Members.SingleAsync(m => m.Id == id));
                await fixture.Db.SaveChangesAsync();
                var row = (await directory.QueryAsync(new GridQueryInput { Keyword = id.ToString() })).Items.ShouldHaveSingleItem();
                row.IsLinked.ShouldBeTrue();
                row.EmployeeDisplayName.ShouldBeNull();
                if (user == fixture.Visible)
                    row.EmployeeId.ShouldBe(user.Id);
                else
                {
                    row.EmployeeId.ShouldBeNull();
                    await Should.ThrowAsync<AbpAuthorizationException>(() =>
                        directory.UnlinkAsync(id, new() { EmployeeId = user.Id, ExpectedVersion = version }));
                }
            }
        });

    private sealed record Scenario(IServiceProvider Services, AbpAdminDbContext Db, IdentityUser Visible,
        IdentityUser Hidden, IdentityRole Job, IdentityRole ScopeRole, OrganizationUnit VisibleUnit,
        OrganizationUnit Shared, OrganizationUnit Other, IdentityUser Contact, IdentityUser Auditor, IdentityUser NoDirectory)
    {
#pragma warning disable CS0618
        public IIdentityUserLookupAppService LegacyLookup => Services.GetRequiredService<IIdentityUserLookupAppService>();
#pragma warning restore CS0618

        public IDisposable SignIn(IdentityUser user, bool scoped = true, params string[] extraRoles)
        {
            var identity = new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, user.Id.ToString())], "Testing");
            identity.AddClaim(new Claim(AbpClaimTypes.ClientId, ScopeRole.Id.ToString()));
            if (scoped)
                foreach (var role in Db.Roles.Local.Where(r => user.Roles.Any(m => m.RoleId == r.Id)))
                    identity.AddClaim(new Claim(AbpClaimTypes.Role, role.Name));
            foreach (var role in extraRoles) identity.AddClaim(new Claim(AbpClaimTypes.Role, role));
            return Services.GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(identity));
        }
    }

    private static async Task WithDirectoryAsync(Func<Scenario, Task> check)
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var db = await services.GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        var suffix = Guid.NewGuid().ToString("N");
        var visibility = new IdentityRole(Guid.NewGuid(), "reader-" + suffix);
        var job = new IdentityRole(Guid.NewGuid(), "job-" + suffix);
        var visibleUnit = new OrganizationUnit(Guid.NewGuid(), "visible-" + suffix);
        var shared = new OrganizationUnit(Guid.NewGuid(), "shared-" + suffix);
        var other = new OrganizationUnit(Guid.NewGuid(), "other-" + suffix);
        var units = services.GetRequiredService<OrganizationUnitManager>();
        foreach (var department in new[] { visibleUnit, shared, other }) await units.CreateAsync(department);
        var rule = new RoleDataScope(Guid.NewGuid(), visibility.Name, DataScopeTypeEnum.Custom,
            purpose: DataScopePurposeEnum.Employees);
        rule.CustomOrganizationUnits.Add(new RoleDataScopeOrganizationUnit(rule.Id, visibleUnit.Id));
        var mailbox = $"visible-{suffix}@example.test";
        var visible = new IdentityUser(Guid.NewGuid(), mailbox, mailbox) { Name = "visible employee" };
        visible.SetEmailConfirmed(true);
        visible.SetPhoneNumber("13700008888", true);
        visible.AddOrganizationUnit(visibleUnit.Id);
        var hidden = new IdentityUser(Guid.NewGuid(), "hidden-" + suffix, $"hidden-{suffix}@example.test");
        foreach (var employee in new[] { visible, hidden })
        {
            employee.AddRole(job.Id);
            employee.AddOrganizationUnit(shared.Id);
        }
        db.AddRange(visibility, job, rule, visible, hidden);
        var grants = services.GetRequiredService<IPermissionDataSeeder>();
        await grants.SeedAsync("R", visibility.Name, [IdentityPermissions.Users.Default]);
        await grants.SeedAsync("C", visibility.Id.ToString(), [IdentityPermissions.UserLookup.Default]);
        async Task<IdentityUser> ActorAsync(string name, params string[] permissions)
        {
            var actor = new IdentityUser(Guid.NewGuid(), name + suffix, name + suffix + "@example.test");
            db.Users.Add(actor);
            if (name == "none")
            {
                await grants.SeedAsync("U", actor.Id.ToString(), permissions);
                return actor;
            }
            var role = new IdentityRole(Guid.NewGuid(), name + suffix);
            var scope = new RoleDataScope(Guid.NewGuid(), role.Name, DataScopeTypeEnum.Custom,
                purpose: DataScopePurposeEnum.Employees);
            scope.CustomOrganizationUnits.Add(new RoleDataScopeOrganizationUnit(scope.Id, visibleUnit.Id));
            actor.AddRole(role.Id);
            db.AddRange(role, scope);
            await grants.SeedAsync("R", role.Name, [
                IdentityPermissions.Users.Default, IdentityPermissions.Roles.Default,
                AbpAdminPermissions.OrganizationUnits.Default, AbpAdminPermissions.Members.Default, .. permissions]);
            return actor;
        }
        var editor = await ActorAsync("editor", IdentityPermissions.Users.Update, IdentityPermissions.Users.Create,
            IdentityPermissions.Users.Delete, IdentityPermissions.Users.ManagePermissions, IdentityPermissions.Users.ManageRoles,
            Fields.ManageAccess, AbpAdminPermissions.OrganizationUnits.ManageMembers, AbpAdminPermissions.Members.Unlink);
        var contact = await ActorAsync("contact", Fields.ViewContact);
        var auditor = await ActorAsync("auditor", Fields.ViewSecurity);
        var noDirectory = await ActorAsync("none", Fields.ViewSecurity, Fields.ViewContact);
        await work.SaveChangesAsync();
        var manager = services.GetRequiredService<IdentityUserManager>();
        (await manager.SetLockoutEnabledAsync(visible, true)).Succeeded.ShouldBeTrue();
        (await manager.SetLockoutEndDateAsync(visible, DateTimeOffset.UtcNow.AddHours(1))).Succeeded.ShouldBeTrue();
        await work.SaveChangesAsync();
        var fixture = new Scenario(services, db, visible, hidden, job, visibility,
            visibleUnit, shared, other, contact, auditor, noDirectory);
        using var actor = fixture.SignIn(editor);
        await check(fixture);
        await work.RollbackAsync();
    }
}
