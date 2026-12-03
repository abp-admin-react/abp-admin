using System.Collections.Generic;
using AbpAdmin.Collection.Localization;
using AbpAdmin.Menus;
using Microsoft.Extensions.Localization;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Collection.Permissions;

[ExposeServices(typeof(IRolePermissionUsageContributor))]
public sealed class CollectionRolePermissionUsageContributor(IStringLocalizer<CollectionResource> text)
    : IRolePermissionUsageContributor, ITransientDependency
{
    private const string Payments = "/operations/payments";
    private const string Adjustments = "/finance/balance-adjustments";

    public IEnumerable<RolePermissionUsage> GetUsages() =>
    [
        new(CollectionPermissions.Payments.Reconcile, text["Usage:Payments"], text["Usage:Reconcile"], false, Payments),
        new(CollectionPermissions.Payments.Refund, text["Usage:Payments"], text["Usage:Refund"], true, Payments),
        new(CollectionPermissions.BalanceAdjustments.Create, text["Usage:Adjustments"], text["Usage:Create"], false,
            Adjustments, "/collection/member-funds"),
        new(CollectionPermissions.BalanceAdjustments.Approve, text["Usage:Adjustments"], text["Usage:Approve"], false, Adjustments),
        new(CollectionPermissions.BalanceAdjustments.Reject, text["Usage:Adjustments"], text["Usage:Reject"], false, Adjustments),
        new(CollectionPermissions.WalletRefunds.Refund, text["Usage:WalletApi"], text["Usage:WalletRefund"], true)
    ];

    public IEnumerable<RolePermissionPageBinding> GetPageBindings() =>
        [new("AbpAdmin.SettingUi.Update", Payments, "/collection/withdrawals", "/web3/operations")];
}
