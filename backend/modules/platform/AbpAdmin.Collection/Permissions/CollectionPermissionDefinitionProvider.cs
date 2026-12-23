using AbpAdmin.Collection.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Collection.Permissions;

public class CollectionPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup(CollectionPermissions.GroupName, L("Permission:Collection"));
        group.AddPermission(CollectionPermissions.Collections.Default, L("Permission:Collections"));
        group.AddPermission(CollectionPermissions.Payments.View, L("Permission:Payments.View"),
            multiTenancySide: MultiTenancySides.Host);
        group.AddPermission(CollectionPermissions.Payments.Reconcile, L("Permission:Payments.Reconcile"),
            multiTenancySide: MultiTenancySides.Host);
        group.AddPermission(CollectionPermissions.Payments.Refund, L("Permission:Payments.Refund"),
            multiTenancySide: MultiTenancySides.Host);
        group.AddPermission(CollectionPermissions.BalanceAdjustments.View, L("Permission:BalanceAdjustments.View"),
            multiTenancySide: MultiTenancySides.Host);
        group.AddPermission(CollectionPermissions.BalanceAdjustments.Create, L("Permission:BalanceAdjustments.Create"),
            multiTenancySide: MultiTenancySides.Host);
        group.AddPermission(CollectionPermissions.BalanceAdjustments.Approve, L("Permission:BalanceAdjustments.Approve"),
            multiTenancySide: MultiTenancySides.Host);
        group.AddPermission(CollectionPermissions.BalanceAdjustments.Reject, L("Permission:BalanceAdjustments.Reject"),
            multiTenancySide: MultiTenancySides.Host);
        group.AddPermission(CollectionPermissions.BalanceAdjustments.ApproveOwn, L("Permission:BalanceAdjustments.ApproveOwn"),
            multiTenancySide: MultiTenancySides.Host).WithProviders(UserPermissionValueProvider.ProviderName);
        group.AddPermission(CollectionPermissions.Network.Admin, L("Permission:Network.Admin"),
            multiTenancySide: MultiTenancySides.Host);
        group.AddPermission(CollectionPermissions.Withdraw.Admin, L("Permission:WithdrawAdmin"),
            multiTenancySide: MultiTenancySides.Host);
        group.AddPermission(CollectionPermissions.WalletRefunds.Refund, L("Permission:WalletRefunds.Refund"),
            multiTenancySide: MultiTenancySides.Host);
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<CollectionResource>(name);
    }
}
