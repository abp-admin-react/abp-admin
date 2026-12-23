using Microsoft.AspNetCore.Mvc;
using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Collection.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Entities;
using Volo.Abp.EntityFrameworkCore;

namespace AbpAdmin.Collection.Services;

[Authorize(CollectionPermissions.Payments.View)]
public class CollectionPaymentAdminAppService(
    IDbContextProvider<CollectionDbContext> dbContextProvider) : ApplicationService
{
    public virtual Task<PagedResultDto<CollectionPaymentAdminDto>> GetListAsync(CollectionPaymentListInput input, CancellationToken cancellationToken = default) =>
        ReadListPageAsync(null, input, cancellationToken);

    [HttpPost("api/app/collection-payment-admin/query")]
    public virtual Task<PagedResultDto<CollectionPaymentAdminDto>> QueryListAsync([FromBody] GridQueryInput grid, [FromQuery] CollectionPaymentListInput input, CancellationToken cancellationToken = default) =>
        ReadListPageAsync(grid, input, cancellationToken);

    private async Task<PagedResultDto<CollectionPaymentAdminDto>> ReadListPageAsync(GridQueryInput? grid, CollectionPaymentListInput input, CancellationToken cancellationToken)
    {
        CurrentTenant.AssertHost();

        var dbContext = await dbContextProvider.GetDbContextAsync();
        var query = dbContext.Collections.AsNoTracking();
        if (input.Channel is { } channel)
        {
            query = query.Where(row => row.Channel == channel);
        }

        if (input.Status is { } status)
        {
            query = query.Where(row => row.Status == status);
        }

        if (input.Filter?.Trim() is { Length: > 0 } filter)
        {
            var search = filter.ToUpperInvariant();
            var identifier = Guid.TryParse(filter, out var parsed) ? parsed : (Guid?)null;
            query = query.Where(row =>
                row.CollectionNo.ToUpper().Contains(search) ||
                (row.ChannelTradeNo != null && row.ChannelTradeNo.ToUpper().Contains(search)) ||
                (identifier.HasValue &&
                    (row.Id == identifier || row.BusinessId == identifier || row.UserId == identifier)));
        }

        var definition = new GridQueryDefinition<ColCollection>()
            .SearchableField("id", x => x.Id.ToString())
            .SearchableField("collectionNo", x => x.CollectionNo)
            .SearchableField("userId", x => x.UserId.ToString())
            .SearchableField("businessId", x => x.BusinessId.ToString())
            .SearchableEnumField("channel", x => x.Channel)
            .SearchableEnumField("currency", x => x.Currency)
            .SearchableEnumField("status", x => x.Status)
            .Field("amount", x => x.Amount)
            .SearchableField("channelTradeNo", x => x.ChannelTradeNo)
            .Field("creationTime", x => x.CreationTime);
        if (grid != null) query = definition.Filter(query, grid);
        var totalCount = await query.LongCountAsync(cancellationToken);
        var ordered = grid is { Sort.Count: > 0 }
            ? definition.OrderBy(query, grid, "creationTime", true, x => x.Id)
            : query.OrderByDescending(row => row.CreationTime).ThenByDescending(row => row.Id);
        var items = await ordered
            .Skip(grid?.SkipCount ?? input.SkipCount)
            .Take(grid?.MaxResultCount ?? Math.Min(input.MaxResultCount, 200))
            .Select(RecordFields)
            .ToListAsync(cancellationToken);

        var names = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>()
            .UserDisplayNamesAsync(items.Select(x => (Guid?)x.UserId), cancellationToken);
        foreach (var item in items)
        {
            item.UserDisplayName = names.GetValueOrDefault(item.UserId);
        }
        return new PagedResultDto<CollectionPaymentAdminDto>(totalCount, items);
    }

    public virtual async Task<CollectionPaymentAdminDto> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        CurrentTenant.AssertHost();

        var dbContext = await dbContextProvider.GetDbContextAsync();
        var payment = await dbContext.Collections.AsNoTracking().Where(item => item.Id == id).Select(RecordFields)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new EntityNotFoundException(typeof(ColCollection), id);
        var names = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>()
            .UserDisplayNamesAsync([payment.UserId], cancellationToken);
        payment.UserDisplayName = names.GetValueOrDefault(payment.UserId);
        return payment;
    }

    private static readonly Expression<Func<ColCollection, CollectionPaymentAdminDto>> RecordFields = row => new CollectionPaymentAdminDto
    {
        Id = row.Id,
        CollectionNo = row.CollectionNo,
        BusinessType = row.BusinessType,
        BusinessId = row.BusinessId,
        UserId = row.UserId,
        Channel = row.Channel.ToString(),
        Currency = row.Currency.ToString(),
        Amount = CollectionAmounts.Format(row.Amount),
        Status = row.Status.ToString(),
        StatusNote = row.StatusNote,
        ChannelResultUnknown = row.ChannelResultUnknown,
        ChannelTradeNo = row.ChannelTradeNo,
        ExpiresAt = row.ExpiresAt,
        CompletedAt = row.CompletedAt,
        CreationTime = row.CreationTime,
    };
}
