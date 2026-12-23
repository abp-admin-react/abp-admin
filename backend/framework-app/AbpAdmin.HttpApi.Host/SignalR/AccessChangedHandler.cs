using System;
using System.Threading.Tasks;
using AbpAdmin.DataScopes;
using AbpAdmin.Identity;
using AbpAdmin.RealTime;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.EventBus;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;

namespace AbpAdmin.SignalR;

public sealed class AccessChangedHandler(
    IUnitOfWorkManager work,
    EmployeeHubMonitor monitor,
    IHubContext<NotificationHub> hub,
    IConfiguration configuration,
    ILogger<AccessChangedHandler> logger) :
    ILocalEventHandler<EntityChangedEventData<PermissionGrant>>,
    ILocalEventHandler<EntityChangedEventData<RoleDataScope>>,
    ILocalEventHandler<EntityChangedEventData<IdentityUserRole>>,
    ILocalEventHandler<EntityChangedEventData<EmployeeAccess>>,
    ITransientDependency
{
    public Task HandleEventAsync(EntityChangedEventData<PermissionGrant> eventData)
    {
        var grant = eventData.Entity;
        if (grant.ProviderName == RolePermissionValueProvider.ProviderName)
            return RoleChanged(grant.TenantId, grant.ProviderKey);
        if (grant.ProviderName == UserPermissionValueProvider.ProviderName && Guid.TryParse(grant.ProviderKey, out var id))
            return UserChanged(id);
        return Task.CompletedTask;
    }

    public Task HandleEventAsync(EntityChangedEventData<RoleDataScope> eventData) =>
        RoleChanged(eventData.Entity.TenantId, eventData.Entity.RoleName);

    /// <summary>角色增减直接通知用户，旧连接的分组可能已过时。</summary>
    public Task HandleEventAsync(EntityChangedEventData<IdentityUserRole> eventData) =>
        UserChanged(eventData.Entity.UserId);

    public async Task HandleEventAsync(EntityChangedEventData<EmployeeAccess> eventData)
    {
        await UserChanged(eventData.Entity.Id);
        work.Current?.OnCompleted(() => monitor.OnCommittedAsync(eventData.Entity));
    }

    private Task RoleChanged(Guid? tenant, string role)
    {
        var group = SignalRGroups.Role(tenant, role);
        return Schedule(group, () => hub.Clients.Group(group));
    }

    private Task UserChanged(Guid id) => Schedule($"user:{id}", () => hub.Clients.User(id.ToString()));

    private Task Schedule(string target, Func<IClientProxy> client)
    {
        var unit = work.Current;
        if (unit == null || !configuration.GetValue("SignalR:Enabled", true)
            || !unit.Items.TryAdd($"{nameof(AccessChangedHandler)}:{target}", true))
            return Task.CompletedTask;

        unit.OnCompleted(async () =>
        {
            try
            {
                await client().SendAsync(RealTimeMessageNames.AccessChanged);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "授权变更已提交，SignalR 推送失败。Message={Message}", RealTimeMessageNames.AccessChanged);
            }
        });
        return Task.CompletedTask;
    }
}
