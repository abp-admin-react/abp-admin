using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Ledger.Integration.Contracts;

[IntegrationService]
public interface ILedgerIntegrationService : IApplicationService
{
    Task<Guid> PostAsync(FinanceBizEvent evt, CancellationToken cancellationToken = default);

    Task<Guid> ReverseAsync(
        string bizType,
        string bizRefId,
        string phase,
        string? batchKey = null,
        CancellationToken cancellationToken = default);

    Task<decimal> GetBalanceAsync(AccountRef account, string currency, CancellationToken cancellationToken = default);

    Task<bool> HasVoucherAsync(
        string bizType,
        string bizRefId,
        string phase,
        string? batchKey = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> FindVoucherRefsAsync(
        string bizType,
        string phase,
        IReadOnlyCollection<string> bizRefIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FinanceUserBalanceLine>> ListUserLiabilityBalancesAsync(
        CancellationToken cancellationToken = default);
}

public sealed record FinanceUserBalanceLine(
    string OwnerId,
    string Currency,
    string AccountCode,
    string Bucket,
    decimal Balance);
