using Microsoft.AspNetCore.Mvc;
using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Ordering.Data;
using AbpAdmin.Ordering.Entities;
using AbpAdmin.Ordering.Orders;
using AbpAdmin.Ordering.Permissions;
using AbpAdmin.Ordering.Services.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.EntityFrameworkCore;

namespace AbpAdmin.Ordering.Services;

/// <summary>
/// 订单没有租户列，只有宿主管理员可查询全部订单。履约仅适用于已支付业务单，完成后不能回冲。
/// 人工退款只追加明细，修改订单状态会破坏支付记录。
/// </summary>
[Authorize(OrderingPermissions.Orders.ViewAll)]
public class OrderAdminAppService : ApplicationService
{
    private readonly IDbContextProvider<OrderingDbContext> _dbContextProvider;
    private readonly OrderPaymentManager _orderPaymentManager;

    public OrderAdminAppService(
        IDbContextProvider<OrderingDbContext> dbContextProvider,
        OrderPaymentManager orderPaymentManager)
    {
        _dbContextProvider = dbContextProvider;
        _orderPaymentManager = orderPaymentManager;
    }

    public virtual async Task<OrderDto> GetAsync(Guid id)
    {
        AssertHost();

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var order = await dbContext.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);
        if (order == null)
        {
            throw new BusinessException(OrderingErrorCodes.OrderNotFound).WithData("OrderId", id);
        }

        var linesByOrder = await OrderServiceHelpers.LoadAnomalyLinesBatchedAsync(dbContext, new[] { id });
        var dto = OrderAppService.Map(order, linesByOrder.GetValueOrDefault(id));
        var names = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>()
            .UserDisplayNamesAsync([order.UserId]);
        dto.UserDisplayName = names.GetValueOrDefault(order.UserId);
        return dto;
    }

    public virtual Task<PagedResultDto<OrderDto>> GetListAsync(OrderListFilterDto filter) =>
        ReadListPageAsync(null, filter);

    [HttpPost("api/app/order-admin/query")]
    public virtual Task<PagedResultDto<OrderDto>> QueryListAsync([FromBody] GridQueryInput grid, [FromQuery] OrderListFilterDto filter) =>
        ReadListPageAsync(grid, filter);

    private async Task<PagedResultDto<OrderDto>> ReadListPageAsync(GridQueryInput? grid, OrderListFilterDto filter)
    {
        AssertHost();

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var query = OrderServiceHelpers.ApplyFilter(dbContext.Orders.AsNoTracking(), filter);

        var definition = OrderServiceHelpers.CreateGridDefinition();
        if (grid != null) query = definition.Filter(query, grid);
        var total = await query.CountAsync();
        var (skip, take) = grid == null ? OrderServiceHelpers.NormalizePaging(filter, def: 50, cap: 500) : (grid.SkipCount, grid.MaxResultCount);
        var items = await (grid == null
            ? query.OrderByDescending(o => o.CreationTime)
            : definition.OrderBy(query, grid, "creationTime", true, x => x.Id))
            .Skip(skip)
            .Take(take)
            .ToListAsync();

        var dtos = items.Select(o => OrderAppService.Map(o, null)).ToList();
        var names = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>()
            .UserDisplayNamesAsync(items.Select(x => (Guid?)x.UserId));
        foreach (var item in dtos)
        {
            item.UserDisplayName = names.GetValueOrDefault(item.UserId);
        }
        return new PagedResultDto<OrderDto>(total, dtos);
    }

    [Authorize(OrderingPermissions.Orders.Fulfill)]
    public virtual async Task<OrderDto> MarkFulfilledAsync(Guid id)
    {
        AssertHost();

        var order = await LoadAsync(id);
        await _orderPaymentManager.MarkFulfilledAsync(order);
        return OrderAppService.Map(await LoadAsync(id), null);
    }

    [Authorize(OrderingPermissions.Orders.RecordManualRefund)]
    public virtual async Task<OrderDto> RecordManualRefundAsync(Guid id, RecordManualRefundInput input)
    {
        AssertHost();

        if (string.IsNullOrWhiteSpace(input.Note) || input.Note.Length > MaxManualRefundNoteLength
            || OrderServiceHelpers.HasControlChars(input.Note))
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                .WithData("Note", $"Note is required, at most {MaxManualRefundNoteLength} chars, control characters not allowed.");
        }

        decimal? amount = null;
        AbpAdmin.Collection.Contracts.CollectionCurrency? currency = null;
        if (!string.IsNullOrWhiteSpace(input.Amount))
        {
            amount = AbpAdmin.Collection.Contracts.CollectionAmounts.Parse(input.Amount);
            if (amount <= 0)
            {
                throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                    .WithData("Amount", "Refund amount must be positive.");
            }

            if (string.IsNullOrEmpty(input.Currency)
                || !Enum.TryParse<AbpAdmin.Collection.Contracts.CollectionCurrency>(input.Currency, ignoreCase: true, out var parsed)
                || !Enum.IsDefined(typeof(AbpAdmin.Collection.Contracts.CollectionCurrency), parsed))
            {
                throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                    .WithData("Currency", "Currency is required with Amount.");
            }

            currency = parsed;
        }

        var order = await LoadAsync(id);
        var balancePaid = order.BalanceTxnId != null
            && order.PayChannel is OrderingPayChannel.BalanceUsdt or OrderingPayChannel.BalanceUsdc;
        var linkedRequestId = string.IsNullOrWhiteSpace(input.LinkedRequestId) ? null : input.LinkedRequestId.Trim();
        if (linkedRequestId != null
            && (linkedRequestId.Length > 64 || OrderServiceHelpers.HasControlChars(linkedRequestId)))
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                .WithData("LinkedRequestId", "LinkedRequestId is at most 64 characters, without control characters.");
        }

        if (linkedRequestId != null)
        {
            if (!balancePaid)
            {
                throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                    .WithData("LinkedRequestId", "Only a balance-paid order can link an existing wallet refund.");
            }

            if (currency.HasValue && currency != order.PayCurrency)
            {
                throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                    .WithData("Currency", "A linked note must use the paid asset, or omit the currency.");
            }
        }

        if (linkedRequestId == null && currency.HasValue && balancePaid)
        {
            var matchesAsset = currency == order.PayCurrency;
            var matchesList = string.Equals(order.Currency, currency.Value.ToString(), StringComparison.OrdinalIgnoreCase);
            if (!matchesAsset && !matchesList)
            {
                throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                    .WithData("Currency", "Refund currency must match the paid asset or the order list currency.");
            }
        }
        else if (currency.HasValue && !string.Equals(order.Currency, currency.Value.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                .WithData("Currency", $"Refund currency must match the order currency ({order.Currency}).");
        }
        var assetAmount = balancePaid && currency == order.PayCurrency;
        if (!assetAmount && amount.HasValue && decimal.Round(amount.Value, 2) != amount.Value)
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                .WithData("Amount", "Refund amount supports at most 2 decimal places.");
        }

        await _orderPaymentManager.AppendManualRefundAsync(
            order.Id, amount, currency, input.Note.Trim(), linkedRequestId);
        return OrderAppService.Map(await LoadAsync(id), null);
    }

    protected virtual void AssertHost()
    {
        OrderServiceHelpers.ThrowIfNotHost(CurrentTenant.Id);
    }

    private const int MaxManualRefundNoteLength = 490;

    private async Task<OrdOrder> LoadAsync(Guid id)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        return await dbContext.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id)
               ?? throw new BusinessException(OrderingErrorCodes.OrderNotFound).WithData("OrderId", id);
    }
}
