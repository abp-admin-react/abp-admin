using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Ledger.Data;
using AbpAdmin.Ledger.Entities;
using AbpAdmin.Ledger.Integration.Contracts;
using AbpAdmin.Ledger.Permissions;
using AbpAdmin.Ledger.Posting;
using AbpAdmin.Ledger.Services.Dtos;
using AbpAdmin.Modules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.EntityFrameworkCore;

namespace AbpAdmin.Ledger.Services;

public class FinManualAdjustAppService : FinanceAppServiceBase
{
    private readonly IDbContextProvider<LedgerDbContext> _dbContextProvider;
    private readonly LedgerPostingEngine _engine;
    private readonly PostingRuleProvider _rules;
    private readonly ILogger<FinManualAdjustAppService> _logger;
    private readonly IDeploymentModuleStateReader _moduleStates;

    public FinManualAdjustAppService(
        IDbContextProvider<LedgerDbContext> dbContextProvider,
        LedgerPostingEngine engine,
        PostingRuleProvider rules,
        ILogger<FinManualAdjustAppService> logger,
        IDeploymentModuleStateReader moduleStates)
    {
        _dbContextProvider = dbContextProvider;
        _engine = engine;
        _rules = rules;
        _logger = logger;
        _moduleStates = moduleStates;
    }

    public virtual async Task<FinManualAdjustDto> GetAsync(Guid id)
    {
        await RequireViewAsync();
        var dto = await MapAsync(await LoadAsync(id));
        await AttachNamesAsync([dto]);
        return dto;
    }

    public virtual Task<PagedResultDto<FinManualAdjustDto>> GetListAsync(FinManualAdjustListInput input) =>
        ReadListPageAsync(null, input);

    [HttpPost("api/app/fin-manual-adjust/query")]
    public virtual Task<PagedResultDto<FinManualAdjustDto>> QueryListAsync([FromBody] GridQueryInput grid, [FromQuery] FinManualAdjustListInput input) =>
        ReadListPageAsync(grid, input);

    private async Task<PagedResultDto<FinManualAdjustDto>> ReadListPageAsync(GridQueryInput? grid, FinManualAdjustListInput input)
    {
        await RequireViewAsync();
        var db = await _dbContextProvider.GetDbContextAsync();
        var q = db.ManualAdjusts.AsNoTracking();
        var statuses = ParseStatuses<FinManualAdjustStatus>(input.Status);
        if (statuses != null)
        {
            q = q.Where(x => statuses.Contains(x.Status));
        }

        if (input.ApplicantId != null)
        {
            q = q.Where(x => x.ApplicantId == input.ApplicantId);
        }

        if (input.StartTime != null)
        {
            q = q.Where(x => x.CreationTime >= input.StartTime);
        }

        if (input.EndTime != null)
        {
            q = q.Where(x => x.CreationTime < input.EndTime);
        }

        if (!string.IsNullOrWhiteSpace(input.Filter))
        {
            q = q.Where(x => x.Reason != null && x.Reason.Contains(input.Filter));
        }

        var definition = new GridQueryDefinition<FinManualAdjust>()
            .SearchableField("id", x => x.Id.ToString())
            .SearchableField("adjustNo", x => "ADJ-" + x.Id.ToString().Substring(0, 8))
            .SearchableField("summary", x => x.Reason)
            .Field("amount", x => x.Amount)
            .SearchableEnumField("status", x => x.Status)
            .SearchableField("applicantName", x => x.ApplicantId.ToString())
            .SearchableField("applicantId", x => x.ApplicantId.ToString())
            .SearchableField("rejectReason", x => x.RejectReason)
            .Field("creationTime", x => x.CreationTime);
        if (grid != null) q = definition.Filter(q, grid);
        var total = await q.CountAsync();
        var (skip, take) = grid == null ? Paging(input) : (grid.SkipCount, grid.MaxResultCount);
        var items = await (grid == null
            ? q.OrderByDescending(x => x.CreationTime)
            : definition.OrderBy(q, grid, "creationTime", true, x => x.Id)).Skip(skip).Take(take).ToListAsync();

        var accounts = await _rules.GetAccountsByIdAsync(
            items.SelectMany(x => new[] { x.DebitAccountId, x.CreditAccountId }));
        var dtos = items.Select(x => Map(x, accounts)).ToList();
        await AttachNamesAsync(dtos);

        return new PagedResultDto<FinManualAdjustDto>(total, dtos);
    }

    public virtual async Task<FinManualAdjustDto> CreateAsync([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateUpdateFinManualAdjustDto? input = null)
    {
        await RequireAnyAsync(FinanceErrorCodes.AdjustCreateDenied, FinancePermissions.Adjust.Create);
        var applicant = RequireUserId();
        await CheckNewManualAdjustAsync();
        var lines = await BuildLinesAsync(input);
        var adjust = new FinManualAdjust(GuidGenerator.Create(), applicant, lines, input!.Reason, CurrentTenant.Id);
        var db = await _dbContextProvider.GetDbContextAsync();
        await db.ManualAdjusts.AddAsync(adjust);
        await db.SaveChangesAsync();
        return await MapAsync(adjust);
    }

    public virtual async Task<FinManualAdjustDto> UpdateAsync(Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateUpdateFinManualAdjustDto? input = null)
    {
        var adjust = await LoadForApplicantAsync(id);
        adjust.Update(await BuildLinesAsync(input), input!.Reason);
        await SaveAsync();
        return await MapAsync(adjust);
    }

    public virtual async Task DeleteAsync(Guid id)
    {
        var adjust = await LoadForApplicantAsync(id);
        adjust.EnsureDeletable();
        var db = await _dbContextProvider.GetDbContextAsync();
        db.ManualAdjusts.Remove(adjust);
        await db.SaveChangesAsync();
    }

    public virtual async Task<FinManualAdjustDto> SubmitAsync(Guid id)
    {
        var adjust = await LoadForApplicantAsync(id, FinanceErrorCodes.AdjustSubmitDenied, FinancePermissions.Adjust.Submit);
        await CheckNewManualAdjustAsync();
        if (string.IsNullOrWhiteSpace(adjust.Reason))
        {
            _logger.LogWarning("Adjust submit rejected: reason required. AdjustId={AdjustId} Code={Code}", id, FinanceErrorCodes.AdjustInvalidInput);
            throw new BusinessException(FinanceErrorCodes.AdjustInvalidInput).WithData("Fields", "reason");
        }

        adjust.Submit(Clock.Now);
        await SaveAsync();
        _logger.LogInformation("Adjust submitted. AdjustId={AdjustId} Status=Pending", id);
        return await MapAsync(adjust);
    }

    public virtual async Task<FinManualAdjustDto> ReopenAsync(Guid id)
    {
        await RequireAnyAsync(FinanceErrorCodes.AdjustCreateDenied, FinancePermissions.Adjust.Create);
        var user = RequireUserId();
        var adjust = await LoadAsync(id);
        if (adjust.ApplicantId != user)
        {
            throw new BusinessException(FinanceErrorCodes.AdjustReopenDenied).WithData("AdjustId", id);
        }

        await CheckNewManualAdjustAsync();
        adjust.Reopen();
        await SaveAsync();
        return await MapAsync(adjust);
    }

    public virtual async Task<FinManualAdjustDto> ApproveAsync(Guid id)
    {
        var (adjust, auditor) = await LoadForAuditAsync(id, FinanceErrorCodes.AdjustApproveDenied, FinancePermissions.Adjust.Approve);
        var debit = (await _rules.GetAccountsByIdAsync(new[] { adjust.DebitAccountId, adjust.CreditAccountId }));
        WalletLedgerGuard.RejectManualAccount(debit[adjust.DebitAccountId].Code);
        WalletLedgerGuard.RejectManualAccount(debit[adjust.CreditAccountId].Code);
        var evt = new FinanceBizEvent(
            FinanceBizTypes.ManualAdjust,
            adjust.Id.ToString("N"),
            FinanceBizTypes.Phases.Post,
            adjust.Currency,
            adjust.Amount,
            From: new AccountRef(debit[adjust.DebitAccountId].Code, adjust.DebitOwnerType, adjust.DebitOwnerId),
            To: new AccountRef(debit[adjust.CreditAccountId].Code, adjust.CreditOwnerType, adjust.CreditOwnerId),
            Summary: adjust.Reason,
            OperatorId: auditor);
        var voucherId = await _engine.PostAsync(evt);
        adjust.MarkPosted(auditor, voucherId, Clock.Now);
        await SaveAsync();
        _logger.LogInformation("Adjust approved and posted. AdjustId={AdjustId} VoucherId={VoucherId} AuditorId={AuditorId}", id, voucherId, auditor);
        return await MapAsync(adjust);
    }

    public virtual async Task<FinManualAdjustDto> RejectAsync(Guid id, RejectFinManualAdjustInput input)
    {
        if (string.IsNullOrWhiteSpace(input.RejectReason))
        {
            throw new BusinessException(FinanceErrorCodes.AdjustRejectReasonRequired);
        }

        var (adjust, auditor) = await LoadForAuditAsync(id, FinanceErrorCodes.AdjustRejectDenied, FinancePermissions.Adjust.Reject);
        adjust.Reject(auditor, input.RejectReason.Trim(), Clock.Now);
        await SaveAsync();
        _logger.LogInformation("Adjust rejected. AdjustId={AdjustId} AuditorId={AuditorId}", id, auditor);
        return await MapAsync(adjust);
    }

    public virtual async Task<FinManualAdjustDto> ReverseAsync(Guid id)
    {
        await RequireAnyAsync(FinanceErrorCodes.AdjustReverseDenied, FinancePermissions.Adjust.Reverse);
        var adjust = await LoadAsync(id);
        adjust.Require(FinManualAdjustStatus.Posted);
        await _engine.EnsureManualReversalAllowedAsync(adjust.VoucherId!.Value);
        var reversal = await _engine.ReverseVoucherAsync(adjust.VoucherId!.Value);
        adjust.MarkReversed(reversal);
        await SaveAsync();
        _logger.LogInformation("Adjust reversed. AdjustId={AdjustId} ReversalVoucherId={ReversalVoucherId} OriginalVoucherId={VoucherId}", id, reversal, adjust.VoucherId);
        return await MapAsync(adjust);
    }

    private async Task CheckNewManualAdjustAsync()
    {
        if (!(await _moduleStates.GetAsync()).IsEnabled(DeploymentModuleIds.Finance))
        {
            throw new BusinessException(DeploymentModuleErrorCodes.Disabled)
                .WithData("ModuleId", DeploymentModuleIds.Finance);
        }
    }

    private async Task<(FinManualAdjust Adjust, Guid Auditor)> LoadForAuditAsync(Guid id, string deniedCode, string permission)
    {
        await RequireAnyAsync(deniedCode, permission);
        var auditor = RequireUserId();
        var adjust = await LoadAsync(id);
        adjust.Require(FinManualAdjustStatus.Pending);
        if (adjust.ApplicantId == auditor
            && !await AuthorizationService.IsGrantedAsync(FinancePermissions.Adjust.ApproveOwn))
        {
            _logger.LogWarning(
                "Manual adjustment self-review denied. AdjustId={AdjustId} AuditorId={AuditorId} Permission={Permission} Code={Code}",
                id, auditor, permission, FinanceErrorCodes.AdjustSelfApproveNotAllowed);
            throw new BusinessException(FinanceErrorCodes.AdjustSelfApproveNotAllowed).WithData("AdjustId", id);
        }

        return (adjust, auditor);
    }

    private Task<FinManualAdjust> LoadForApplicantAsync(Guid id) =>
        LoadForApplicantAsync(id, FinanceErrorCodes.AdjustCreateDenied, FinancePermissions.Adjust.Create);

    private async Task<FinManualAdjust> LoadForApplicantAsync(Guid id, string deniedCode, string permission)
    {
        await RequireAnyAsync(deniedCode, permission);
        var user = RequireUserId();
        var adjust = await LoadAsync(id);
        if (adjust.ApplicantId != user)
        {
            throw new BusinessException(FinanceErrorCodes.AdjustNotApplicant).WithData("AdjustId", id);
        }

        return adjust;
    }

    private async Task<FinManualAdjust> LoadAsync(Guid id)
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        return await db.ManualAdjusts.FirstOrDefaultAsync(x => x.Id == id)
               ?? throw new BusinessException(FinanceErrorCodes.AdjustNotFound).WithData("AdjustId", id);
    }

    private async Task SaveAsync()
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        await db.SaveChangesAsync();
    }

    private Task RequireViewAsync() =>
        RequireAnyAsync(null,
            FinancePermissions.Voucher.View, FinancePermissions.Adjust.Create, FinancePermissions.Adjust.Submit,
            FinancePermissions.Adjust.Approve, FinancePermissions.Adjust.Reject, FinancePermissions.Adjust.Reverse);

    private async Task<FinManualAdjustLines> BuildLinesAsync(CreateUpdateFinManualAdjustDto? input)
    {
        var invalid = new System.Collections.Generic.List<string>();
        if (input?.Amount is not { } amount || amount <= 0 || amount > FinanceBizEvent.MaxAmount
            || decimal.Round(amount, 18) != amount) invalid.Add("amount");
        if (input?.Currency is not { } currency
            || currency.Trim() is not { Length: > 0 } trimmed
            || trimmed.Length > LedgerConsts.MaxCurrencyLength
            || trimmed.Any(c => !char.IsAsciiLetterOrDigit(c)))
        {
            invalid.Add("currency");
        }
        if (string.IsNullOrWhiteSpace(input?.DebitAccountCode)) invalid.Add("debitAccountCode");
        if (invalid.Count > 0)
        {
            throw new BusinessException(FinanceErrorCodes.AdjustInvalidInput).WithData("Fields", string.Join(",", invalid));
        }

        var debit = await _rules.GetAccountAsync(input!.DebitAccountCode!);
        var credit = await _rules.GetAccountAsync(string.IsNullOrWhiteSpace(input.CreditAccountCode)
            ? FinanceAccountCodes.ManualAdjust
            : input.CreditAccountCode);
        WalletLedgerGuard.RejectManualAccount(debit.Code);
        WalletLedgerGuard.RejectManualAccount(credit.Code);
        var debitOwner = input.DebitOwnerId ?? "";
        var creditOwner = input.CreditOwnerId ?? "";
        if (debit.Id == credit.Id && input.DebitOwnerType == input.CreditOwnerType && debitOwner == creditOwner)
        {
            throw new BusinessException(FinanceErrorCodes.InvalidEvent).WithData("Field", "same sub-account on both sides");
        }

        var normalizedCurrency = input.Currency!.Trim().ToUpperInvariant();
        return new FinManualAdjustLines(input.Amount!.Value, normalizedCurrency, debit.Id, input.DebitOwnerType, debitOwner,
            credit.Id, input.CreditOwnerType, creditOwner);
    }

    private async Task AttachNamesAsync(IReadOnlyList<FinManualAdjustDto> items)
    {
        var names = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>()
            .UserDisplayNamesAsync(items.SelectMany(x => new Guid?[] { x.ApplicantId, x.AuditorId }));
        foreach (var item in items)
        {
            item.ApplicantName = names.GetValueOrDefault(item.ApplicantId);
            item.AuditorName = item.AuditorId is { } auditor ? names.GetValueOrDefault(auditor) : null;
        }
    }

    private async Task<FinManualAdjustDto> MapAsync(FinManualAdjust x)
    {
        var accounts = await _rules.GetAccountsByIdAsync(new[] { x.DebitAccountId, x.CreditAccountId });
        return Map(x, accounts);
    }

    private static FinManualAdjustDto Map(FinManualAdjust x, System.Collections.Generic.Dictionary<Guid, FinAccount> accounts)
    {
        return new FinManualAdjustDto
        {
            Id = x.Id,
            ApplicantId = x.ApplicantId,
            AuditorId = x.AuditorId,
            Amount = x.Amount,
            Currency = x.Currency,
            DebitAccountCode = accounts.TryGetValue(x.DebitAccountId, out var d) ? d.Code : "",
            DebitOwnerType = x.DebitOwnerType,
            DebitOwnerId = x.DebitOwnerId,
            CreditAccountCode = accounts.TryGetValue(x.CreditAccountId, out var c) ? c.Code : "",
            CreditOwnerType = x.CreditOwnerType,
            CreditOwnerId = x.CreditOwnerId,
            Reason = x.Reason,
            RejectReason = x.RejectReason,
            Status = x.Status,
            SubmittedAt = x.SubmittedAt,
            AuditedAt = x.AuditedAt,
            VoucherId = x.VoucherId,
            ReversalVoucherId = x.ReversalVoucherId,
            CreationTime = x.CreationTime,
        };
    }
}
