using System.Collections.Generic;
using AbpAdmin.Ledger.Localization;
using AbpAdmin.Menus;
using Microsoft.Extensions.Localization;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Ledger.Permissions;

[ExposeServices(typeof(IRolePermissionUsageContributor))]
public sealed class FinanceRolePermissionUsageContributor(IStringLocalizer<LedgerResource> text)
    : IRolePermissionUsageContributor, ITransientDependency
{
    public IEnumerable<RolePermissionUsage> GetUsages() =>
    [
        new(FinancePermissions.Adjust.ApproveOwn, text["Usage:ManualAdjustments"], text["Usage:ApproveOwn"], true,
            "/finance/vouchers"),
        new(FinancePermissions.Reconcile.Run, text["Usage:Reconciliation"], text["Usage:Run"], false,
            "/finance/reconcile"),
        new(FinancePermissions.Scope.Agent, text["Usage:DataScope"], text["Usage:Agent"], true),
        new(FinancePermissions.Scope.All, text["Usage:DataScope"], text["Usage:All"], true),
        // The published key may be consumed by extensions. Keep existing grants individually reviewable.
        new(FinancePermissions.Ledger.Export, text["Usage:ExportCompatibility"], text["Usage:Export"], true)
    ];

    public IEnumerable<RolePermissionPageBinding> GetPageBindings() =>
        [new("AbpAdmin.SettingUi.Update", "/finance/overview")];
}
