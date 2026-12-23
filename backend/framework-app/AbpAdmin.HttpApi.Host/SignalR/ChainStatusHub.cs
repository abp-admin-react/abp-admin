using System;
using System.Threading.Tasks;
using AbpAdmin.Collection.Permissions;
using AbpAdmin.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Volo.Abp.AspNetCore.SignalR;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Security.Claims;

namespace AbpAdmin.SignalR;

[Authorize]
[HubRoute("/signalr-hubs/chain-status")]
public class ChainStatusHub : AbpHub
{
    private readonly IPermissionChecker _permissionChecker;

    public ChainStatusHub(IPermissionChecker permissionChecker)
    {
        _permissionChecker = permissionChecker;
    }

    public override async Task OnConnectedAsync()
    {
        if (CurrentTenant.Id != null || CurrentUser.TenantId != null || !CurrentUser.IsAuthenticated ||
            CurrentUser.Id is not Guid userId || Context.User == null ||
            EmployeeTicket.Read(Context.User) is not { TenantId: null } ticket || ticket.Key.UserId != userId)
        {
            Logger.LogWarning("ChainStatusHub 拒绝连接，资金推送要求已认证的宿主用户身份。ConnectionId={ConnectionId}",
                Context.ConnectionId);
            Context.Abort();
            return;
        }

        var grants = await _permissionChecker.IsGrantedAsync(
            [CollectionPermissions.Collections.Default, CollectionPermissions.Network.Admin, CollectionPermissions.Withdraw.Admin]);
        if (!grants.Result.ContainsValue(PermissionGrantResult.Granted))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, ChainHubGroups.ForRecipient(userId, ticket.Key.Version, null));
        if (Context.User?.FindFirst(AbpClaimTypes.ClientId)?.Value is { Length: > 0 } client)
            await Groups.AddToGroupAsync(Context.ConnectionId, ChainHubGroups.ForRecipient(userId, ticket.Key.Version, client));
        await base.OnConnectedAsync();
        Logger.LogDebug("ChainStatusHub connected. ConnectionId={ConnectionId} UserId={UserId}",
            Context.ConnectionId, CurrentUser.Id);
    }
}

public static class ChainHubGroups
{
    internal static string ForRecipient(Guid userId, Guid version, string? client) => client == null
        ? SignalRGroups.Employee(userId, version)
        : $"{SignalRGroups.Employee(userId, version)}:client:{client}";

    public const string ScanProgressEvent = "ChainScanProgress";

    public const string DepositChangedEvent = "ChainDepositChanged";

    public const string SweepChangedEvent = "ChainSweepChanged";

    public const string VaultCheckEvent = "ChainVaultCheck";

    public const string HotWalletChangedEvent = "ChainHotWalletChanged";
}
