using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.RealTime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.Linq;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

/// <summary>部门增撤角色或成员后，旧连接还没有加入新角色组，按受影响用户重新核验。</summary>
public sealed class DepartmentRoleSessionHandler(IUnitOfWorkManager work, IServiceScopeFactory scopes) :
    ILocalEventHandler<EntityChangedEventData<OrganizationUnitRole>>,
    ILocalEventHandler<EntityChangedEventData<IdentityUserOrganizationUnit>>,
    ILocalEventHandler<EntityChangedEventData<OrganizationUnit>>,
    ITransientDependency
{
    private sealed class Changes
    {
        public HashSet<Guid> Roles { get; } = [];
        public HashSet<Guid> Departments { get; } = [];
        public HashSet<Guid> Users { get; } = [];
        public bool DirectoryChanged { get; set; }
    }

    public Task HandleEventAsync(EntityChangedEventData<OrganizationUnitRole> eventData) =>
        Schedule(eventData.Entity.TenantId, changes => changes.Departments.Add(eventData.Entity.OrganizationUnitId));

    public Task HandleEventAsync(EntityChangedEventData<IdentityUserOrganizationUnit> eventData) =>
        Schedule(eventData.Entity.TenantId, changes =>
        {
            changes.Users.Add(eventData.Entity.UserId);
            changes.DirectoryChanged = true;
        });

    public Task HandleEventAsync(EntityChangedEventData<OrganizationUnit> eventData) =>
        Schedule(eventData.Entity.TenantId, changes => changes.DirectoryChanged = true);

    internal Task ScheduleRenameAsync(Guid? tenantId, Guid roleId) =>
        Schedule(tenantId, changes => changes.Roles.Add(roleId));

    private Task Schedule(Guid? tenantId, Action<Changes> add)
    {
        var transaction = work.Current;
        var key = $"{nameof(DepartmentRoleSessionHandler)}:{tenantId}";
        if (transaction != null && transaction.Items.TryGetValue(key, out var existing))
        {
            add((Changes)existing!);
            return Task.CompletedTask;
        }
        var changes = new Changes();
        add(changes);
        if (transaction == null) return RefreshAsync(tenantId, changes);
        transaction.Items[key] = changes;
        transaction.OnCompleted(() => RefreshAsync(tenantId, changes));
        return Task.CompletedTask;
    }

    private async Task RefreshAsync(Guid? tenantId, Changes changes)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ICurrentTenant>().Change(tenantId);
        var logger = services.GetRequiredService<ILogger<DepartmentRoleSessionHandler>>();
        var resolved = changes.Departments.Count == 0 && changes.Roles.Count == 0;
        for (var attempt = 1; attempt <= 2 && !resolved; attempt++)
        {
            try
            {
                await CollectMembersAsync(tenantId, changes);
                resolved = true;
            }
            catch (Exception error)
            {
                logger.LogError(error, "角色变更已提交，成员查询失败。Tenant={TenantId} Roles={Roles} Departments={Departments} Attempt={Attempt}",
                    tenantId, changes.Roles, changes.Departments, attempt);
            }
        }
        if (changes.Users.Count == 0 && !changes.DirectoryChanged) return;
        var cache = services.GetRequiredService<IdentityDynamicClaimsPrincipalContributorCache>();
        foreach (var batch in changes.Users.Chunk(32))
            await Task.WhenAll(batch.Select(ClearAsync));
        var notifier = services.GetRequiredService<IRealTimeNotifier>();
        if (changes.Users.Count > 0)
            await notifier.NotifyUsersAsync(changes.Users, new RealTimeMessage { Name = RealTimeMessageNames.AccessChanged });

        if (changes.DirectoryChanged)
            await notifier.NotifyTenantAsync(tenantId, new RealTimeMessage { Name = RealTimeMessageNames.EmployeeDirectoryChanged });

        async Task ClearAsync(Guid userId)
        {
            try
            {
                await cache.ClearAsync(userId, tenantId);
            }
            catch (Exception exception)
            {
                logger.LogError(exception,
                    "角色变更已提交，用户 {UserId} 的动态角色缓存清理失败。", userId);
            }
        }
    }

    private async Task CollectMembersAsync(Guid? tenantId, Changes changes)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ICurrentTenant>().Change(tenantId);
        using var read = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: false);
        foreach (var roleId in changes.Roles)
        {
            changes.Users.UnionWith(await services.GetRequiredService<IIdentityUserRepository>()
                .GetUserIdListByRoleIdAsync(roleId));
            var departments = await services.GetRequiredService<IOrganizationUnitRepository>().GetListByRoleIdAsync(roleId);
            changes.Departments.UnionWith(departments.Select(unit => unit.Id));
        }
        if (changes.Departments.Count > 0)
        {
            var ids = changes.Departments.ToArray();
            var links = await services.GetRequiredService<IRepository<IdentityUserOrganizationUnit>>().GetQueryableAsync();
            changes.Users.UnionWith(await services.GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(
                links.Where(link => link.TenantId == tenantId && ids.Contains(link.OrganizationUnitId))
                    .Select(link => link.UserId).Distinct()));
        }
        await read.CompleteAsync();
    }
}
