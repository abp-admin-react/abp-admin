using System;
using System.Threading.Tasks;
using AbpAdmin.Collection.Balances;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Collection.Services;

public class WalletLedgerAppService : ApplicationService
{
    private readonly WalletLedgerBaselineService _baseline;
    private readonly CollectionBalanceManager _balances;

    public WalletLedgerAppService(WalletLedgerBaselineService baseline, CollectionBalanceManager balances)
    {
        _baseline = baseline;
        _balances = balances;
    }

    [Authorize(CollectionPermissions.Collections.Default)]
    public virtual Task<WalletLedgerBaselineReport> GetBaselineAsync()
    {
        CurrentTenant.AssertHost();
        return _baseline.BuildAsync();
    }

    [Authorize(CollectionPermissions.WalletRefunds.Refund)]
    public virtual Task<WalletRefundHoldResult> RefundAsync(WalletRefundInput input)
    {
        CurrentTenant.AssertHost();
        return _balances.RefundWalletAsync(input.OriginalDebitTxnId, input.RequestId, CollectionAmounts.Parse(input.Amount));
    }

    [Authorize(CollectionPermissions.WalletRefunds.Refund)]
    public virtual Task ConfirmHoldAsync(WalletRefundConfirmInput input)
    {
        CurrentTenant.AssertHost();
        return _balances.ConfirmWalletRefundHoldAsync(input.OriginalDebitTxnId, input.RequestId);
    }
}

public class WalletRefundInput
{
    public Guid OriginalDebitTxnId { get; set; }

    public string RequestId { get; set; } = default!;

    public string Amount { get; set; } = default!;
}

public class WalletRefundConfirmInput
{
    public Guid OriginalDebitTxnId { get; set; }

    public string RequestId { get; set; } = default!;
}
