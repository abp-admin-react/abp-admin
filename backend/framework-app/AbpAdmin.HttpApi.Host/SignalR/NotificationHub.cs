using System;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Volo.Abp.AspNetCore.SignalR;

namespace AbpAdmin.SignalR;

[Authorize]
[HubRoute("/signalr-hubs/notification")]
public class NotificationHub : AbpHub
{
    public override async Task OnConnectedAsync()
    {
        if (Context.User == null || EmployeeTicket.Read(Context.User) is not { } ticket)
        {
            Context.Abort();
            return;
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, SignalRGroups.Employee(ticket.Key.UserId, ticket.Key.Version));
        await Groups.AddToGroupAsync(Context.ConnectionId, SignalRGroups.Tenant(CurrentTenant.Id));
        foreach (var role in CurrentUser.Roles)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, SignalRGroups.Role(CurrentTenant.Id, role));
        }

        await base.OnConnectedAsync();

        Logger.LogDebug(
            "SignalR connected. ConnectionId={ConnectionId} UserId={UserId} TenantId={TenantId}",
            Context.ConnectionId, CurrentUser.Id, CurrentTenant.Id);
    }
}

internal static class SignalRGroups
{
    internal static string Employee(Guid userId, Guid version) => $"employee:{userId:N}:{version:N}";

    internal static string Tenant(Guid? tenantId) => $"tenant:{tenantId}";

    internal static string Role(Guid? tenantId, string name) => $"{Tenant(tenantId)}:role:{name.ToUpperInvariant()}";
}
