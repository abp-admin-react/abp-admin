using System.Threading.Tasks;
using AbpAdmin.Collection.Permissions;
using Contracts = AbpAdmin.Collection.Contracts;
using Microsoft.AspNetCore.SignalR;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.SignalR;

/// <summary>按当前准入与读取权限通知刷新，交易、钱包、金库明细只走受保护的查询接口。</summary>
public class SignalRChainPushNotifier(IHubContext<ChainStatusHub> hub, IChainPushAudience audience)
    : Contracts.IChainPushNotifier, ITransientDependency
{
    private static readonly string[] Operations = [CollectionPermissions.Collections.Default, CollectionPermissions.Network.Admin];
    private static readonly string[] Network = [CollectionPermissions.Network.Admin];
    private static readonly string[] HotWallet = [CollectionPermissions.Withdraw.Admin];

    public Task PushScanProgressAsync(Contracts.ChainScanProgressEto progress) =>
        PublishAsync(Network, ChainHubGroups.ScanProgressEvent, progress);

    public Task PushDepositChangedAsync(Contracts.ChainDepositChangedEto deposit) =>
        PublishAsync(Operations, ChainHubGroups.DepositChangedEvent);

    public Task PushSweepChangedAsync(Contracts.ChainSweepChangedEto sweep) =>
        PublishAsync(Operations, ChainHubGroups.SweepChangedEvent);

    public Task PushVaultCheckAsync(Contracts.ChainVaultCheckEto check) =>
        PublishAsync(Operations, ChainHubGroups.VaultCheckEvent);

    public Task PushHotWalletChangedAsync(Contracts.ChainHotWalletChangedEto transaction) =>
        PublishAsync(HotWallet, ChainHubGroups.HotWalletChangedEvent);

    private async Task PublishAsync(string[] permissions, string eventName, Contracts.ChainScanProgressEto? progress = null)
    {
        var groups = await audience.GetGroupsAsync(permissions);
        if (groups.Count > 0)
            await hub.Clients.Groups(groups).SendCoreAsync(eventName, progress == null ? [] : [progress]);
    }
}
