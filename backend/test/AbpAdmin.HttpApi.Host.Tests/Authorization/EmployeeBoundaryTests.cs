using System;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using AbpAdmin.Account;
using AbpAdmin.ClientErrors;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;

namespace AbpAdmin.Authorization;

public class EmployeeBoundaryTests
{
    private static ClaimsPrincipal Principal(Guid userId, string? marker = null)
    {
        var identity = new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, userId.ToString()),
            new Claim(AbpClaimTypes.Role, "admin")], "Testing");
        if (marker != null) identity.AddClaim(new Claim(marker, Guid.NewGuid().ToString()));
        return new ClaimsPrincipal(identity);
    }

    [RequiresHostDatabaseFact]
    public async Task Old_host_admin_is_renamed_once_preserving_its_identity_password_and_role()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var db = await services.GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        var before = await db.Users.AsNoTracking().Include(u => u.Roles).SingleAsync(u => u.UserName == "superadmin");
        await db.Database.ExecuteSqlAsync($"""
            DELETE FROM "AppEmployeeAccess" WHERE "Id" = {before.Id};
            UPDATE "AbpUsers" SET "UserName" = 'admin', "NormalizedUserName" = 'ADMIN' WHERE "Id" = {before.Id};
            """);
        var bootstrap = services.GetRequiredService<AbpAdminPermissionDataSeedContributor>();
        await bootstrap.SeedAsync(new DataSeedContext());
        await bootstrap.SeedAsync(new DataSeedContext());
        var after = await db.Users.AsNoTracking().Include(u => u.Roles).SingleAsync(u => u.UserName == "superadmin");
        after.Id.ShouldBe(before.Id);
        after.PasswordHash.ShouldBe(before.PasswordHash);
        after.SecurityStamp.ShouldNotBe(before.SecurityStamp);
        after.Roles.Select(r => r.RoleId).ShouldBe(before.Roles.Select(r => r.RoleId), ignoreOrder: true);
        (await db.EmployeeAccess.CountAsync(e => e.Id == before.Id && e.IsBuiltIn && e.IsEnabled)).ShouldBe(1);
        (await db.Users.AnyAsync(u => u.UserName == "admin")).ShouldBeFalse();
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Two_reserved_host_logins_stop_upgrade_without_replacing_either_identity()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var db = await services.GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        var root = await db.Users.AsNoTracking().SingleAsync(u => u.UserName == "superadmin");
        var staff = new IdentityUser(Guid.NewGuid(), "employee-" + Guid.NewGuid().ToString("N"), "staff-" + Guid.NewGuid().ToString("N") + "@example.test");
        var users = services.GetRequiredService<IdentityUserManager>();
        (await users.CreateAsync(staff)).Succeeded.ShouldBeTrue();
        await work.SaveChangesAsync();
        await Should.ThrowAsync<AbpIdentityResultException>(() => users.SetUserNameAsync(staff, "admin"));
        db.ChangeTracker.Clear();
        await db.Database.ExecuteSqlAsync($"""
            UPDATE "AbpUsers" SET "UserName" = 'admin', "NormalizedUserName" = 'ADMIN' WHERE "Id" = {staff.Id}
            """);
        var bootstrap = services.GetRequiredService<AbpAdminPermissionDataSeedContributor>();
        await Should.ThrowAsync<InvalidOperationException>(() => bootstrap.SeedAsync(new DataSeedContext()));
        (await db.Users.AsNoTracking().SingleAsync(u => u.UserName == "superadmin")).Id.ShouldBe(root.Id);
        (await db.Users.AsNoTracking().SingleAsync(u => u.UserName == "admin")).Id.ShouldBe(staff.Id);
        (await db.EmployeeAccess.AnyAsync(e => e.Id == staff.Id)).ShouldBeFalse();
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Direct_admin_role_does_not_enroll_a_historical_user_and_switched_sessions_cannot_approve_it()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var db = await services.GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        var staff = new IdentityUser(Guid.NewGuid(), "pending-" + Guid.NewGuid().ToString("N"), "staff-" + Guid.NewGuid().ToString("N") + "@example.test");
        var users = services.GetRequiredService<IdentityUserManager>();
        (await users.CreateAsync(staff)).Succeeded.ShouldBeTrue();
        (await users.AddToRoleAsync(staff, "admin")).Succeeded.ShouldBeTrue();
        await work.SaveChangesAsync();
        var root = (await users.FindByNameAsync("superadmin")).ShouldNotBeNull();
        var access = services.GetRequiredService<IEmployeeAccessAppService>();
        var identity = services.GetRequiredService<ICurrentPrincipalAccessor>();
        using var original = identity.Change(Principal(root.Id));
        foreach (var marker in new[] { EmployeeRegistry.SwitchedAccountClaim, AbpClaimTypes.ImpersonatorUserId })
        {
            using var switched = identity.Change(Principal(root.Id, marker));
            var denied = await Should.ThrowAsync<BusinessException>(() =>
                access.UpdateAsync(staff.Id, new ChangeEmployeeAccessInput { Enabled = true }));
            denied.Code.ShouldBe(ClientErrorCodes.Forbidden);
            await Should.ThrowAsync<BusinessException>(() => services.GetRequiredService<IMyMembershipAppService>().GetAsync());
        }
        (await db.EmployeeAccess.AnyAsync(e => e.Id == staff.Id)).ShouldBeFalse();
        var auditing = services.GetRequiredService<IAuditingManager>();
        using var audit = auditing.BeginScope();
        await access.UpdateAsync(staff.Id, new ChangeEmployeeAccessInput { Enabled = true });
        await work.SaveChangesAsync();
        var admission = auditing.Current!.Log.EntityChanges
            .Single(c => c.EntityTypeFullName == typeof(EmployeeAccess).FullName && c.EntityId == staff.Id.ToString());
        admission.PropertyChanges.ShouldContain(p => p.PropertyName == nameof(EmployeeAccess.IsEnabled));
        admission.PropertyChanges.ShouldNotContain(p => p.PropertyName == nameof(EmployeeAccess.SessionVersion));
        var row = await db.EmployeeAccess.SingleAsync(e => e.Id == staff.Id);
        row.IsEnabled.ShouldBeTrue();
        row.IsBuiltIn.ShouldBeFalse();
        using var actor = identity.Change(Principal(staff.Id));
        var simulate = services.GetRequiredService<ImpersonationManager>();
        await Should.ThrowAsync<BusinessException>(() => simulate.CreateUserImpersonationAsync(root.Id));
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Hub_recheck_requires_matching_user_tenant_version_and_session()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: false);
        var root = (await services.GetRequiredService<IdentityUserManager>().FindByNameAsync("superadmin")).ShouldNotBeNull();
        var registry = services.GetRequiredService<EmployeeRegistry>();
        var version = (await registry.CurrentVersionAsync(root.Id, null)).ShouldNotBeNull();
        var cookie = new EmployeeTicketKey(root.Id, version, null);
        var expired = new EmployeeTicketKey(root.Id, Guid.NewGuid(), null);
        var absent = new EmployeeTicketKey(root.Id, version, Guid.NewGuid().ToString("N"));
        var valid = await registry.FindActiveTicketsAsync(null, [cookie, expired, absent]);
        valid.ShouldHaveSingleItem().ShouldBe(cookie);
        (await registry.FindActiveTicketsAsync(Guid.NewGuid(), [cookie])).ShouldBeEmpty();
        await work.CompleteAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Existing_admin_with_an_unsafe_default_role_stops_upgrade()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        var tenantId = Guid.NewGuid();
        using var tenant = services.GetRequiredService<ICurrentTenant>().Change(tenantId);
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var roles = services.GetRequiredService<IdentityRoleManager>();
        var role = new IdentityRole(Guid.NewGuid(), "admin", tenantId) { IsDefault = true, IsStatic = true };
        (await roles.CreateAsync(role)).Succeeded.ShouldBeTrue();
        var user = new IdentityUser(Guid.NewGuid(), "admin", "staff-" + Guid.NewGuid().ToString("N") + "@example.test", tenantId);
        (await services.GetRequiredService<IdentityUserManager>().CreateAsync(user)).Succeeded.ShouldBeTrue();
        await work.SaveChangesAsync();
        var seed = services.GetRequiredService<AbpAdminPermissionDataSeedContributor>();
        await Should.ThrowAsync<InvalidOperationException>(() => seed.SeedAsync(new DataSeedContext(tenantId)));
        (await services.GetRequiredService<EmployeeRegistry>().IsBuiltInAsync(user.Id)).ShouldBeFalse();
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Employee_may_only_consume_current_unexpired_proof_from_own_tenant()
    {
        using var scope = (await HostTestBed.HostTask).Services.CreateScope();
        var services = scope.ServiceProvider;
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var db = await services.GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        var root = (await services.GetRequiredService<IdentityUserManager>().FindByNameAsync("superadmin")).ShouldNotBeNull();
        using var actor = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(Principal(root.Id));
        var service = services.GetRequiredService<IMyMembershipAppService>();
        async Task<ConnectMemberInput> Issue(Guid? tenant, int minutes, bool stale = false)
        {
            var id = Guid.NewGuid();
            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            var digest = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(code)));
            var version = Guid.NewGuid();
            var email = $"{id:N}@example.test";
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO "AppMembers" ("Id","TenantId","Email","NormalizedEmail","Nickname","IsEnabled","CreationTime","Version")
                VALUES ({id},{tenant}::uuid,{email},{email.ToUpperInvariant()},'member',true,now(),{version});
                INSERT INTO "AppMemberLinkChallenges" ("Id","TenantId","Digest","MemberVersion","ExpiresAt")
                VALUES ({id},{tenant}::uuid,{digest},{(stale ? Guid.NewGuid() : version)}, (now() AT TIME ZONE 'utc') + {minutes} * interval '1 minute');
                """);
            return new ConnectMemberInput { Code = code };
        }

        foreach (var input in new[] { await Issue(null, -1), await Issue(Guid.NewGuid(), 5), await Issue(null, 5, true) })
        {
            var error = await Should.ThrowAsync<BusinessException>(() => service.ConnectAsync(input));
            error.Code.ShouldBe(ClientErrorCodes.ValidationFailed);
            (await service.GetAsync()).MemberId.ShouldBeNull();
        }
        var valid = await Issue(null, 5);
        var auditing = services.GetRequiredService<IAuditingManager>();
        using var audit = auditing.BeginScope();
        await service.ConnectAsync(valid);
        var member = (await service.GetAsync()).MemberId.ShouldNotBeNull();
        (await db.Set<MemberLinkChallenge>().AnyAsync(c => c.Id == member)).ShouldBeFalse();
        var log = auditing.Current!.Log;
        log.Actions.ShouldNotContain(a => a.Parameters != null && a.Parameters.Contains(valid.Code));
        log.EntityChanges.ShouldContain(c => c.EntityTypeFullName == typeof(EmployeeAccess).FullName &&
            c.PropertyChanges.Any(p => p.PropertyName == nameof(EmployeeAccess.MemberId)));
        log.EntityChanges.Where(c => c.EntityTypeFullName == typeof(MemberLinkChallenge).FullName)
            .SelectMany(c => c.PropertyChanges).ShouldNotContain(p => p.PropertyName == nameof(MemberLinkChallenge.Digest));
        var directory = services.GetRequiredService<IMemberDirectoryAppService>();
        var row = await db.Members.SingleAsync(m => m.Id == member);
        var denied = await Should.ThrowAsync<BusinessException>(() =>
            directory.UpdateStatusAsync(member, new ChangeMemberStatusInput { Enabled = false, ExpectedVersion = row.Version }));
        denied.Code.ShouldBe(ClientErrorCodes.Forbidden);
        await work.RollbackAsync();
    }
}
