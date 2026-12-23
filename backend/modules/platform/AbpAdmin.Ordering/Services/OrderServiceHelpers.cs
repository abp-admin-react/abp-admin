using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.Ordering.Data;
using AbpAdmin.Ordering.Entities;
using Microsoft.EntityFrameworkCore;
using AbpAdmin.Ordering.Services.Dtos;
using Volo.Abp;
using Volo.Abp.Timing;

namespace AbpAdmin.Ordering.Services;

internal static class OrderServiceHelpers
{
    public static string NextOrderNo(IClock clock)
    {
        return "ORD" + clock.Now.ToString("yyyyMMddHHmmssfff")
               + System.Random.Shared.Next(100000, 1000000)
                   .ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public static bool HasControlChars(string text)
    {
        foreach (var c in text)
        {
            if (char.IsControl(c))
            {
                return true;
            }
        }

        return false;
    }

    public static void ThrowIfNotHost(Guid? tenantId)
    {
        if (tenantId != null)
        {
            throw new BusinessException(OrderingErrorCodes.HostOnly);
        }
    }

    public static OrderAnomalyLineDto Map(OrdPaymentAnomalyLine line)
    {
        return new OrderAnomalyLineDto
        {
            Id = line.Id,
            Amount = line.Amount == null ? null : AbpAdmin.Collection.Contracts.CollectionAmounts.Format(line.Amount.Value),
            Currency = line.Currency?.ToString(),
            CollectionId = line.CollectionId,
            ChannelTradeNo = line.ChannelTradeNo,
            Note = line.Note,
            CreationTime = line.CreationTime,
        };
    }

    public static GridQueryDefinition<OrdOrder> CreateGridDefinition() =>
        new GridQueryDefinition<OrdOrder>()
            .SearchableField("orderNo", x => x.OrderNo)
            .SearchableField("id", x => x.Id.ToString())
            .SearchableField("userId", x => x.UserId.ToString())
            .SearchableField("subject", x => x.Subject)
            .Field("amount", x => x.Amount)
            .Field("payAmount", x => x.PayAmount)
            .SearchableField("currency", x => x.Currency)
            .SearchableEnumField("status", x => x.Status)
            .SearchableEnumField("payChannel", x => x.PayChannel)
            .SearchableEnumField("orderType", x => x.OrderType)
            .Field("creationTime", x => x.CreationTime)
            .Field("paymentAnomaly", x => x.PaymentAnomaly);

    public static (int Skip, int Take) NormalizePaging(OrderListFilterDto filter, int def, int cap)
    {
        var skip = Math.Max(0, filter.SkipCount);
        var take = filter.MaxResultCount <= 0 ? def : Math.Min(filter.MaxResultCount, cap);
        return (skip, take);
    }

    public static async Task<System.Collections.Generic.Dictionary<Guid, System.Collections.Generic.List<Dtos.OrderAnomalyLineDto>>>
        LoadAnomalyLinesBatchedAsync(OrderingDbContext dbContext, System.Collections.Generic.IEnumerable<Guid> orderIds)
    {
        var ids = orderIds.ToList();
        if (ids.Count == 0)
        {
            return new();
        }

        var lines = await dbContext.PaymentAnomalyLines.AsNoTracking()
            .Where(l => ids.Contains(l.OrderId))
            .OrderBy(l => l.CreationTime)
            .ToListAsync();
        return lines
            .GroupBy(l => l.OrderId)
            .ToDictionary(g => g.Key, g => g.Select(Map).ToList());
    }

    public static IQueryable<OrdOrder> ApplyFilter(IQueryable<OrdOrder> query, OrderListFilterDto filter)
    {
        if (!string.IsNullOrEmpty(filter.OrderType) && Enum.TryParse<OrderType>(filter.OrderType, out var type))
        {
            query = query.Where(o => o.OrderType == type);
        }

        if (!string.IsNullOrEmpty(filter.Status) && Enum.TryParse<OrderStatus>(filter.Status, out var status))
        {
            query = query.Where(o => o.Status == status);
        }

        if (filter.HasAnomaly == true)
        {
            query = query.Where(o => o.PaymentAnomaly);
        }

        if (filter.UserId != null)
        {
            query = query.Where(o => o.UserId == filter.UserId);
        }

        if (filter.BalanceTxnId != null)
        {
            query = query.Where(o => o.BalanceTxnId == filter.BalanceTxnId);
        }

        return query;
    }
}
