using Microsoft.AspNetCore.Mvc;
using AbpAdmin.Grids;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using AbpAdmin.Ledger.Data;
using AbpAdmin.Ledger.Entities;
using AbpAdmin.Ledger.Integration.Contracts;
using AbpAdmin.Ledger.Permissions;
using AbpAdmin.Ledger.Services.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.EntityFrameworkCore;

namespace AbpAdmin.Ledger.Services;

/// <summary>对账默认排除演示凭证。按过账时间使用左闭右开的 UTC 区间，输入须带时区，否则相邻区间可能重复统计或漏记。</summary>
[Authorize(FinancePermissions.Ledger.View)]
public class FinReconcileAppService : FinanceAppServiceBase
{
    private readonly IDbContextProvider<LedgerDbContext> _db;
    private readonly Volo.Abp.Uow.IUnitOfWorkManager _unitOfWorkManager;

    public FinReconcileAppService(IDbContextProvider<LedgerDbContext> db, Volo.Abp.Uow.IUnitOfWorkManager unitOfWorkManager)
    {
        _db = db;
        _unitOfWorkManager = unitOfWorkManager;
    }

    private sealed class ReconcileMetrics
    {
        public Guid Id { get; set; }
        public DateTime? RangeStart { get; set; }
        public DateTime? RangeEnd { get; set; }
        public int DiffCount { get; set; }
    }

    public virtual Task<PagedResultDto<FinReconcileRunDto>> GetListAsync(FinReconcileListInput input) =>
        ReadListPageAsync(null, input);

    [HttpPost("api/app/fin-reconcile/query")]
    public virtual Task<PagedResultDto<FinReconcileRunDto>> QueryListAsync([FromBody] GridQueryInput grid, [FromQuery] FinReconcileListInput input) =>
        ReadListPageAsync(grid, input);

    private async Task<PagedResultDto<FinReconcileRunDto>> ReadListPageAsync(GridQueryInput? grid, FinReconcileListInput input)
    {
        if (await ResolveAgentScopeAsync() != null)
        {
            throw new AbpAuthorizationException(code: AbpAuthorizationErrorCodes.GivenPolicyHasNotGranted);
        }

        var db = await _db.GetDbContextAsync();
        var q = db.ReconcileRuns.AsNoTracking();
        if (!input.IncludeDemo)
        {
            q = q.Where(r => !r.IncludeDemo);
        }

        if (input.StartTime != null) q = q.Where(r => r.CreationTime >= input.StartTime);
        if (input.EndTime != null) q = q.Where(r => r.CreationTime < input.EndTime);
        var metrics = db.Database.SqlQuery<ReconcileMetrics>($"""
            SELECT "Id", NULLIF("ScopeJson"->>'rangeStart', '')::timestamptz AS "RangeStart",
                   NULLIF("ScopeJson"->>'rangeEnd', '')::timestamptz AS "RangeEnd",
                   GREATEST(COALESCE(jsonb_array_length("DiffJson"->'projectionDiffs'), 0)
                            + CASE WHEN "DiffJson"->>'unbalanced' = 'true' THEN 1 ELSE 0 END,
                            CASE WHEN "HasDiff" THEN 1 ELSE 0 END) AS "DiffCount"
            FROM "FinReconcileRuns"
            """);
        var definition = new GridQueryDefinition<FinReconcileRun>()
            .Field("rangeStart", x => metrics.Where(r => r.Id == x.Id).Select(r => r.RangeStart).FirstOrDefault())
            .Field("rangeEnd", x => metrics.Where(r => r.Id == x.Id).Select(r => r.RangeEnd).FirstOrDefault())
            .Field("diffCount", x => metrics.Where(r => r.Id == x.Id).Select(r => r.DiffCount).FirstOrDefault())
            .SearchableField("type", x => x.RunType)
            .SearchableField("status", x => x.HasDiff ? "HasDiff" : "Done")
            .Field("excludedDemo", x => !x.IncludeDemo)
            .Field("createdAt", x => x.CreationTime);
        if (grid != null) q = definition.Filter(q, grid);
        var total = await q.CountAsync();
        var (skip, take) = grid == null ? Paging(input) : (grid.SkipCount, grid.MaxResultCount);
        var items = await (grid == null
            ? q.OrderByDescending(r => r.CreationTime)
            : definition.OrderBy(q, grid, "createdAt", true, x => x.Id)).Skip(skip).Take(take).ToListAsync();
        return new PagedResultDto<FinReconcileRunDto>(total, items.Select(Map).ToList());
    }

    [Authorize(FinancePermissions.Reconcile.Run)]
    public virtual async Task<FinReconcileRunDto> RunAsync(FinReconcileRunInput input)
    {
        if (await ResolveAgentScopeAsync() != null)
        {
            throw new AbpAuthorizationException(code: AbpAuthorizationErrorCodes.GivenPolicyHasNotGranted);
        }

        using var rrUow = _unitOfWorkManager.Begin(
            new Volo.Abp.Uow.AbpUnitOfWorkOptions
            {
                IsTransactional = true,
                IsolationLevel = System.Data.IsolationLevel.RepeatableRead,
            },
            requiresNew: true);
        var db = await _db.GetDbContextAsync();
        var entryQ = from e in db.Entries.AsNoTracking()
                     join v in db.Vouchers.AsNoTracking() on e.VoucherId equals v.Id
                     select new { e, v };
        if (!input.IncludeDemo) entryQ = entryQ.Where(x => !x.v.IsDemo);
        var rangeStart = ToUtc(input.RangeStart, "rangeStart");
        var rangeEnd = ToUtc(input.RangeEnd, "rangeEnd");
        if (rangeStart != null && rangeEnd != null && rangeStart >= rangeEnd)
        {
            throw new BusinessException(FinanceErrorCodes.ReconcileInvalidRange).WithData("Reason", "rangeStart must be earlier than rangeEnd");
        }

        if (rangeStart != null) entryQ = entryQ.Where(x => x.v.PostedTime >= rangeStart);
        if (rangeEnd != null) entryQ = entryQ.Where(x => x.v.PostedTime < rangeEnd);

        {
            var totals = await entryQ.GroupBy(_ => 1)
                .Select(g => new { Debit = g.Sum(x => x.e.Debit), Credit = g.Sum(x => x.e.Credit) })
                .FirstOrDefaultAsync();
            var debit = totals?.Debit ?? 0m;
            var credit = totals?.Credit ?? 0m;
            var unbalanced = debit != credit;

            var subIds = await entryQ.Select(x => x.e.SubAccountId).Distinct().ToListAsync();
            var projDiffs = await (
                from s in db.SubAccounts.AsNoTracking()
                where subIds.Contains(s.Id)
                join a in db.Accounts.AsNoTracking() on s.AccountId equals a.Id
                join p in db.BalanceProjections.AsNoTracking() on s.Id equals p.SubAccountId into pj
                from p in pj.DefaultIfEmpty()
                select new { s.Id, a.NormalSide, Proj = p != null ? p.Balance : 0m }).ToListAsync();

            var entrySums = await db.Entries.AsNoTracking().Where(e => subIds.Contains(e.SubAccountId))
                .GroupBy(e => e.SubAccountId)
                .Select(g => new { g.Key, D = g.Sum(e => e.Debit), C = g.Sum(e => e.Credit) })
                .ToDictionaryAsync(x => x.Key);

            var diffs = projDiffs.Select(x =>
            {
                entrySums.TryGetValue(x.Id, out var sum);
                var expected = sum == null ? 0m
                    : (x.NormalSide == Integration.Contracts.FinNormalSide.Debit ? sum.D - sum.C : sum.C - sum.D);
                return new { SubAccountId = x.Id, Expected = expected, Actual = x.Proj, Diff = x.Proj - expected };
            }).Where(d => d.Diff != 0m).ToList();

            var hasDiff = unbalanced || diffs.Count > 0;
            var run = new FinReconcileRun(GuidGenerator.Create(), string.IsNullOrWhiteSpace(input.RunType) ? "ledger-internal" : input.RunType, CurrentTenant.Id)
            {
                IncludeDemo = input.IncludeDemo,
                HasDiff = hasDiff,
                ScopeJson = JsonSerializer.Serialize(new { rangeStart = Iso(rangeStart), rangeEnd = Iso(rangeEnd), includeDemo = input.IncludeDemo }),
                DiffJson = JsonSerializer.Serialize(new { debit, credit, unbalanced, projectionDiffs = diffs }),
            };
            await db.ReconcileRuns.AddAsync(run);
            await db.SaveChangesAsync();
            await rrUow.CompleteAsync();
            return Map(run);
        }
    }

    private static DateTime? ToUtc(DateTime? value, string field)
    {
        if (value == null) return null;
        if (value.Value.Kind == DateTimeKind.Unspecified)
        {
            throw new BusinessException(FinanceErrorCodes.ReconcileInvalidRange).WithData("Reason", field + " must be UTC with 'Z'");
        }

        return DateTime.SpecifyKind(value.Value.ToUniversalTime(), DateTimeKind.Unspecified);
    }

    private static string? Iso(DateTime? utc) => utc?.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");

    private static FinReconcileRunDto Map(FinReconcileRun r) => new()
    {
        Id = r.Id,
        RunType = r.RunType,
        IncludeDemo = r.IncludeDemo,
        HasDiff = r.HasDiff,
        DiffJson = r.DiffJson,
        ScopeJson = r.ScopeJson,
        CreationTime = r.CreationTime,
    };
}
