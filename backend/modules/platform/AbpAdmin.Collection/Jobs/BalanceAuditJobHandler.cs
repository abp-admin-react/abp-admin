using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Data;
using AbpAdmin.ScheduledJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;

namespace AbpAdmin.Collection.Jobs;

[ExposeServices(typeof(IScheduledJobHandler), typeof(BalanceAuditJobHandler))]
public class BalanceAuditJobHandler : IScheduledJobHandler, ITransientDependency
{
    public string JobType => ScheduledJobConsts.BalanceAuditJobType;

    public string DisplayNameKey => "ScheduledJobType:BalanceAudit";

    private readonly IDbContextProvider<CollectionDbContext> _dbContextProvider;
    private readonly ILogger<BalanceAuditJobHandler> _logger;

    public BalanceAuditJobHandler(
        IDbContextProvider<CollectionDbContext> dbContextProvider,
        ILogger<BalanceAuditJobHandler> logger)
    {
        _dbContextProvider = dbContextProvider;
        _logger = logger;
    }

    [UnitOfWork(isTransactional: false)]
    public virtual async Task ExecuteAsync(ScheduledJobContext context)
    {
        foreach (var row in await QueryMismatchesAsync())
        {
            _logger.LogWarning(
                "账本不平：用户 {UserId} {Currency} 可用 {SumTxns}≠{Balance}，冻结 {SumFrozen}≠{Frozen}（{Side}）",
                row.UserId, row.Currency, row.SumTxns, row.Balance, row.SumFrozen, row.Frozen,
                row.OnlyOnBalanceSide ? "仅余额侧有记录" : "两侧都有记录");
        }
    }

    [UnitOfWork(isTransactional: false)]
    public virtual async Task<System.Collections.Generic.List<AuditRow>> QueryMismatchesAsync()
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        return await dbContext.Database
            .SqlQueryRaw<AuditRow>(@"SELECT COALESCE(t.""UserId"", b.""UserId"") AS ""UserId"",
                                       COALESCE(t.""Currency"", b.""Currency"") AS ""Currency"",
                                       COALESCE(t.""SumTxns"", 0) AS ""SumTxns"", COALESCE(b.""Balance"", 0) AS ""Balance"",
                                       COALESCE(t.""SumFrozen"", 0) AS ""SumFrozen"", COALESCE(b.""Frozen"", 0) AS ""Frozen"",
                                       (t.""UserId"" IS NULL) AS ""OnlyOnBalanceSide""
                                FROM (SELECT ""UserId"", ""Currency"",
                                              SUM(CASE WHEN ""Action"" = 'WithdrawSettle' THEN 0 ELSE ""Amount"" END) AS ""SumTxns"",
                                              SUM(CASE WHEN ""Action"" = 'WithdrawSettle' THEN ""Amount""
                                                       WHEN ""Action"" IN ('WithdrawFreeze', 'WithdrawUnfreeze') THEN -""Amount""
                                                       ELSE 0 END) AS ""SumFrozen""
                                      FROM ""ColBalanceTxns"" GROUP BY ""UserId"", ""Currency"") t
                                FULL JOIN ""ColBalances"" b
                                  ON b.""UserId"" = t.""UserId"" AND b.""Currency"" = t.""Currency""
                                WHERE COALESCE(t.""SumTxns"", 0) <> COALESCE(b.""Balance"", 0)
                                   OR COALESCE(t.""SumFrozen"", 0) <> COALESCE(b.""Frozen"", 0)")
            .ToListAsync();
    }
}

public record AuditRow(
    Guid UserId, int Currency, decimal SumTxns, decimal Balance,
    decimal SumFrozen, decimal Frozen, bool OnlyOnBalanceSide);
