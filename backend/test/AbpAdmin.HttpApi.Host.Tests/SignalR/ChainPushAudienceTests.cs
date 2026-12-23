using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Permissions;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;

namespace AbpAdmin.SignalR;

public class ChainPushAudienceTests
{
    [RequiresHostDatabaseFact]
    public async Task Routing_Follows_Committed_Host_Users_Roles_Organizations_And_Client_Grants()
    {
        var app = await HostTestBed.HostTask;
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var audience = services.GetRequiredService<IChainPushAudience>();
        var units = services.GetRequiredService<IUnitOfWorkManager>();
        var databases = services.GetRequiredService<IDbContextProvider<AbpAdminDbContext>>();
        var suffix = Guid.NewGuid().ToString("N");
        var role = new IdentityRole(Guid.NewGuid(), "role-" + suffix);
        var replacement = new IdentityRole(Guid.NewGuid(), role.Name);
        var unit = new OrganizationUnit(Guid.NewGuid(), "unit-" + suffix);
        var client = "client-" + suffix;
        const string permission = CollectionPermissions.Network.Admin;
        IdentityUser User(string prefix, Guid? tenant = null) =>
            new(Guid.NewGuid(), prefix + suffix, prefix + suffix + "@test.local", tenant);

        var member = User("member");
        member.AddRole(role.Id);
        var inherited = User("inherited");
        inherited.AddOrganizationUnit(unit.Id);
        unit.AddRole(role.Id);
        var direct = User("direct");
        var other = User("other");
        var disabled = User("disabled");
        disabled.SetIsActive(false);
        var foreign = User("tenant", Guid.NewGuid());
        var pending = User("pending");
        var registered = new[] { member, inherited, direct, other, disabled, foreign };
        var versions = new System.Collections.Generic.Dictionary<Guid, Guid>();
        string Group(IdentityUser user, string? appId = null) =>
            ChainHubGroups.ForRecipient(user.Id, versions[user.Id], appId);
        var roleGrant = new PermissionGrant(Guid.NewGuid(), permission, "R", role.Name);
        var directGrant = new PermissionGrant(Guid.NewGuid(), permission, "U", direct.Id.ToString());
        var clientGrant = new PermissionGrant(Guid.NewGuid(), permission, "C", client);

        async Task WriteAsync(Func<AbpAdminDbContext, Task> write)
        {
            using var transaction = units.Begin(requiresNew: true, isTransactional: true);
            var db = await databases.GetDbContextAsync();
            await write(db);
            await transaction.CompleteAsync();
        }

        await WriteAsync(async db =>
        {
            await services.GetRequiredService<OrganizationUnitManager>().CreateAsync(unit);
            db.AddRange(role, member, inherited, direct, other, disabled, foreign, pending, roleGrant, directGrant, clientGrant);
            await db.SaveChangesAsync();
            foreach (var user in registered)
            {
                using var tenant = services.GetRequiredService<ICurrentTenant>().Change(user.TenantId);
                await services.GetRequiredService<EmployeeRegistry>().EnrollAsync(user.Id);
                versions[user.Id] = (await db.EmployeeAccess.IgnoreQueryFilters().SingleAsync(e => e.Id == user.Id)).SessionVersion;
            }
        });
        try
        {
            var before = await audience.GetGroupsAsync([permission]);
            foreach (var user in new[] { member, inherited, direct })
            {
                before.ShouldContain(Group(user));
                before.ShouldNotContain(Group(user, client));
            }
            before.ShouldContain(Group(other, client));
            before.ShouldNotContain(Group(other));
            before.ShouldNotContain(group => group.Contains(pending.Id.ToString("N")));
            foreach (var user in new[] { disabled, foreign })
            {
                before.ShouldNotContain(Group(user, client));
                before.ShouldNotContain(Group(user));
            }

            var readers = new[] { member.Id, inherited.Id, direct.Id, other.Id };
            async Task ChangeAdmission(bool enabled) => await WriteAsync(async db =>
            {
                foreach (var employee in await db.EmployeeAccess.Where(e => readers.Contains(e.Id)).ToListAsync())
                {
                    employee.ChangeAdmission(enabled);
                    versions[employee.Id] = employee.SessionVersion;
                }
            });
            var oldGroups = new[] { Group(member), Group(inherited), Group(direct), Group(other, client) };
            await ChangeAdmission(false);
            var revoked = await audience.GetGroupsAsync([permission]);
            foreach (var id in readers)
                revoked.ShouldNotContain(group => group.Contains(id.ToString("N")));
            await ChangeAdmission(true);
            var restored = await audience.GetGroupsAsync([permission]);
            foreach (var old in oldGroups) restored.ShouldNotContain(old);
            foreach (var user in new[] { member, inherited, direct }) restored.ShouldContain(Group(user));
            restored.ShouldContain(Group(other, client));

            await WriteAsync(async db =>
            {
                await db.Roles.Where(r => r.Id == role.Id).ExecuteUpdateAsync(update =>
                    update.SetProperty(r => r.Name, role.Name + "-new").SetProperty(r => r.NormalizedName, role.NormalizedName + "-NEW"));
                var reassigned = await db.Users.Include(u => u.Roles).SingleAsync(u => u.Id == other.Id);
                reassigned.AddRole(replacement.Id);
                db.Roles.Add(replacement);
                var user = await db.Users.SingleAsync(u => u.Id == direct.Id);
                user.SetIsActive(false);
                await db.Set<PermissionGrant>().Where(g => g.Id == clientGrant.Id).ExecuteDeleteAsync();
            });
            var after = await audience.GetGroupsAsync([permission]);
            after.ShouldContain(Group(other));
            foreach (var user in new[] { member, inherited, direct, other })
                after.ShouldNotContain(Group(user, client));
            foreach (var user in new[] { member, inherited, direct })
                after.ShouldNotContain(Group(user));
        }
        finally
        {
            await WriteAsync(async db =>
            {
                var userIds = registered.Append(pending).Select(u => u.Id).ToArray();
                await db.Set<PermissionGrant>().Where(g => g.Id == roleGrant.Id || g.Id == directGrant.Id || g.Id == clientGrant.Id)
                    .ExecuteDeleteAsync();
                await db.EmployeeAccess.IgnoreQueryFilters().Where(e => userIds.Contains(e.Id)).ExecuteDeleteAsync();
                await db.Users.IgnoreQueryFilters().Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();
                await db.OrganizationUnits.Where(u => u.Id == unit.Id).ExecuteDeleteAsync();
                await db.Roles.Where(r => r.Id == role.Id || r.Id == replacement.Id).ExecuteDeleteAsync();
            });
        }
    }
}
