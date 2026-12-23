using AbpAdmin.Collection.Entities;
using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Chain;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using Microsoft.EntityFrameworkCore;

namespace AbpAdmin.Collection.Services;

internal static class BalanceQueries
{
    public static async Task<List<MyBalanceDto>> GetBalancesAsync(CollectionDbContext dbContext, Guid userId)
    {
        var rows = await dbContext.Balances.AsNoTracking()
            .Where(b => b.UserId == userId)
            .ToDictionaryAsync(b => b.Currency, b => new { b.Balance, b.Frozen });

        var result = new List<MyBalanceDto>();
        foreach (var currency in new[] { CollectionCurrency.Usdt, CollectionCurrency.Usdc })
        {
            var row = rows.TryGetValue(currency, out var v) ? v : new { Balance = 0m, Frozen = 0m };
            result.Add(new MyBalanceDto
            {
                Currency = currency.ToString(),
                Balance = CollectionAmounts.Format(row.Balance),
                Frozen = CollectionAmounts.Format(row.Frozen),
                Total = CollectionAmounts.Format(row.Balance + row.Frozen),
            });
        }

        return result;
    }

    public static async Task<(int Total, List<BalanceTxnDto> Items)> GetTxnsAsync(
        CollectionDbContext dbContext, Guid userId,
        int skipCount, int maxResultCount, DateTime? fromTime = null, DateTime? toTime = null,
        Guid? txnId = null, Guid? withdrawalId = null, GridQueryInput? grid = null)
    {
        var query = dbContext.BalanceTxns.AsNoTracking()
            .Where(t => t.UserId == userId);
        if (txnId.HasValue)
        {
            query = query.Where(t => t.Id == txnId.Value);
        }
        if (withdrawalId.HasValue)
        {
            query = query.Where(t => t.BusinessType == CollectionBusinessTypes.Withdraw && t.BusinessId == withdrawalId.Value);
        }
        if (fromTime.HasValue)
        {
            query = query.Where(t => t.CreationTime >= fromTime.Value);
        }
        if (toTime.HasValue)
        {
            query = query.Where(t => t.CreationTime < toTime.Value);
        }

        var definition = new GridQueryDefinition<ColBalanceTxn>()
            .SearchableField("id", x => x.Id.ToString())
            .Field("seq", x => x.Seq)
            .SearchableField("action", x => x.Action)
            .Field("amount", x => x.Amount)
            .SearchableEnumField("currency", x => x.Currency)
            .Field("balanceAfter", x => x.BalanceAfter)
            .SearchableField("businessType", x => x.BusinessType)
            .SearchableField("txHash", x => dbContext.DepositOrders.Where(d => d.UserId == x.UserId && x.Action == BalanceActions.DepositCredit && d.Id.ToString() == x.IdempotencyKey).Select(d => d.TxHash).FirstOrDefault())
            .Field("creationTime", x => x.CreationTime);
        if (grid != null) query = definition.Filter(query, grid);
        var total = await query.CountAsync();
        var rows = await (grid == null ? query.OrderByDescending(t => t.Seq)
            : definition.OrderBy(query, grid, "seq", true, t => t.Id))
            .Skip(Math.Max(0, skipCount))
            .Take(maxResultCount)
            .Select(t => new
            {
                t.Id,
                t.Action,
                Currency = t.Currency.ToString(),
                Amount = CollectionAmounts.Format(t.Amount),
                BalanceAfter = CollectionAmounts.Format(t.BalanceAfter),
                t.CreationTime,
                t.BusinessType,
                t.BusinessId,
                t.RefTxnId,
                t.IdempotencyKey,
            })
            .ToListAsync();

        var txHashByTxnId = new Dictionary<Guid, Guid>();
        foreach (var t in rows.Where(x => x.Action == BalanceActions.DepositCredit))
        {
            if (BalanceIdempotencyKeys.TryParseDepositOrder(t.IdempotencyKey, out var depositOrderId))
            {
                txHashByTxnId[t.Id] = depositOrderId;
            }
        }

        var depositOrderIds = txHashByTxnId.Values.Distinct().ToList();
        var txHashByDepositOrderId = depositOrderIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await dbContext.DepositOrders.AsNoTracking()
                .Where(o => o.UserId == userId && depositOrderIds.Contains(o.Id))
                .Select(o => new { o.Id, o.TxHash })
                .ToDictionaryAsync(x => x.Id, x => x.TxHash);

        var items = rows.Select(t => new BalanceTxnDto
        {
            Id = t.Id,
            Action = t.Action,
            Currency = t.Currency,
            Amount = t.Amount,
            BalanceAfter = t.BalanceAfter,
            CreationTime = t.CreationTime,
            BusinessType = t.BusinessType,
            BusinessId = t.BusinessId,
            RefTxnId = t.RefTxnId,
            DepositOrderId = txHashByTxnId.TryGetValue(t.Id, out var linkedDepositId)
                             && txHashByDepositOrderId.ContainsKey(linkedDepositId) ? linkedDepositId : null,
            TxHash = t.Action == BalanceActions.DepositCredit
                     && txHashByTxnId.TryGetValue(t.Id, out var depositOrderId)
                     && txHashByDepositOrderId.TryGetValue(depositOrderId, out var txHash)
                ? txHash
                : null,
        }).ToList();

        return (total, items);
    }
}
