using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Ledger.Integration.Contracts;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Uow;

namespace AbpAdmin.Ledger.Posting;

[RemoteService(IsEnabled = false)]
public class LedgerIntegrationService : ApplicationService, ILedgerIntegrationService
{
    private readonly LedgerPostingEngine _engine;

    public LedgerIntegrationService(LedgerPostingEngine engine)
    {
        _engine = engine;
    }

    [UnitOfWork(isTransactional: true)]
    public virtual Task<Guid> PostAsync(FinanceBizEvent evt, CancellationToken cancellationToken = default) =>
        _engine.PostAsync(evt);

    [UnitOfWork(isTransactional: true)]
    public virtual Task<Guid> ReverseAsync(string bizType, string bizRefId, string phase, string? batchKey = null,
        CancellationToken cancellationToken = default) =>
        _engine.ReverseAsync(bizType, bizRefId, phase, batchKey);

    public virtual Task<decimal> GetBalanceAsync(AccountRef account, string currency, CancellationToken cancellationToken = default) =>
        _engine.GetBalanceAsync(account, currency);

    public virtual Task<bool> HasVoucherAsync(string bizType, string bizRefId, string phase, string? batchKey = null,
        CancellationToken cancellationToken = default) =>
        _engine.HasVoucherAsync(bizType, bizRefId, phase, batchKey);

    public virtual Task<IReadOnlyList<string>> FindVoucherRefsAsync(
        string bizType, string phase, IReadOnlyCollection<string> bizRefIds, CancellationToken cancellationToken = default) =>
        _engine.FindVoucherRefsAsync(bizType, phase, bizRefIds);

    public virtual Task<IReadOnlyList<FinanceUserBalanceLine>> ListUserLiabilityBalancesAsync(
        CancellationToken cancellationToken = default) =>
        _engine.ListUserLiabilityBalancesAsync();
}
