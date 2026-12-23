using System.Linq;
using AbpAdmin.Grids;
using AbpAdmin.Ledger.Entities;
using AbpAdmin.Ledger.Services.Dtos;

namespace AbpAdmin.Ledger.Services;

internal static class VoucherQueries
{
    internal static IQueryable<FinVoucher> ApplyFilters(IQueryable<FinVoucher> q, FinListInput input)
    {
        if (input.StartTime != null) q = q.Where(v => v.CreationTime >= input.StartTime);
        if (input.EndTime != null) q = q.Where(v => v.CreationTime < input.EndTime);
        if (!string.IsNullOrWhiteSpace(input.Filter))
        {
            q = q.Where(v => v.BizRefId.Contains(input.Filter) || (v.Summary != null && v.Summary.Contains(input.Filter)));
        }
        return q;
    }

    internal static GridQueryDefinition<FinVoucher> Grid() =>
        new GridQueryDefinition<FinVoucher>()
            .SearchableField("id", x => x.Id.ToString())
            .SearchableField("userId", x => x.UserId.ToString())
            .SearchableField("bizRefId", x => x.BizRefId)
            .SearchableField("bizType", x => x.BizType)
            .SearchableField("phase", x => x.Phase)
            .SearchableEnumField("status", x => x.Status)
            .SearchableField("agentId", x => x.AgentId.ToString())
            .Field("isDemo", x => x.IsDemo)
            .Field("creationTime", x => x.CreationTime)
            .SearchableField("summary", x => x.Summary)
            .Field("amount", x => x.Amount);
}
