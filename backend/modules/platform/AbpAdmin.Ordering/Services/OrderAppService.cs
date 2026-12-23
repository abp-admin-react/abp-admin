using Microsoft.AspNetCore.Mvc;
using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Modules;
using AbpAdmin.Ordering.Data;
using Microsoft.Extensions.Logging;
using AbpAdmin.Ordering.Entities;
using AbpAdmin.Ordering.Orders;
using AbpAdmin.Ordering.Quotes;
using AbpAdmin.Ordering.Services.Dtos;
using AbpAdmin.Ordering.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Settings;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace AbpAdmin.Ordering.Services;

/// <summary>订单没有租户列，必须限制宿主身份并按当前用户查询，否则会泄露他人订单。</summary>
[Authorize]
public class OrderAppService : ApplicationService
{
    private readonly IDbContextProvider<OrderingDbContext> _dbContextProvider;
    private readonly QuoteManager _quoteManager;
    private readonly OrderPaymentManager _orderPaymentManager;
    private readonly ISettingProvider _settingProvider;
    private readonly IClock _clock;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IDeploymentModuleStateReader _moduleStates;

    public OrderAppService(
        IDbContextProvider<OrderingDbContext> dbContextProvider,
        QuoteManager quoteManager,
        OrderPaymentManager orderPaymentManager,
        ISettingProvider settingProvider,
        IClock clock,
        IUnitOfWorkManager unitOfWorkManager,
        IDeploymentModuleStateReader moduleStates)
    {
        _dbContextProvider = dbContextProvider;
        _quoteManager = quoteManager;
        _orderPaymentManager = orderPaymentManager;
        _settingProvider = settingProvider;
        _clock = clock;
        _unitOfWorkManager = unitOfWorkManager;
        _moduleStates = moduleStates;
    }

    public virtual async Task<OrderDto> CreateAsync(CreateOrderInput input)
    {
        AssertHost();
        if (!(await _moduleStates.GetAsync()).IsEnabled(DeploymentModuleIds.Orders))
        {
            throw new BusinessException(DeploymentModuleErrorCodes.Disabled)
                .WithData("ModuleId", DeploymentModuleIds.Orders);
        }

        var amount = AbpAdmin.Collection.Contracts.CollectionAmounts.Parse(input.Amount);
        if (amount <= 0 || decimal.Round(amount, 2) != amount || amount >= 10_000_000_000_000_000m)
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                .WithData("Amount", input.Amount);
        }

        if (string.IsNullOrWhiteSpace(input.Subject)
            || input.Subject.Trim().Length > OrderingConsts.MaxSubjectLength
            || OrderServiceHelpers.HasControlChars(input.Subject))
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                .WithData("Subject", "Subject is required, at most " + OrderingConsts.MaxSubjectLength + " chars, control characters not allowed.");
        }

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var order = new OrdOrder(GuidGenerator.Create())
        {
            OrderNo = OrderServiceHelpers.NextOrderNo(_clock),
            UserId = CurrentUser.Id!.Value,
            OrderType = OrderType.Business,
            Subject = input.Subject.Trim(),
            Amount = amount,
            Currency = "USD",
            Status = OrderStatus.PendingPayment,
            ExpiresAt = _clock.Now.AddHours(await GetExpiryHoursAsync()),
            CreationTime = _clock.Now,
        };

        await dbContext.Orders.AddAsync(order);
        await dbContext.SaveChangesAsync();
        return Map(order, null);
    }

    public virtual async Task<OrderDto> GetAsync(Guid id)
    {
        AssertHost();

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var order = await dbContext.Orders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == id && o.UserId == CurrentUser.Id!.Value);
        if (order == null)
        {
            throw new BusinessException(OrderingErrorCodes.OrderNotFound).WithData("OrderId", id);
        }

        var linesByOrder = await OrderServiceHelpers.LoadAnomalyLinesBatchedAsync(dbContext, new[] { order.Id });
        return Map(order, linesByOrder.GetValueOrDefault(order.Id));
    }

    public virtual Task<PagedResultDto<OrderDto>> GetListAsync(OrderListFilterDto filter) =>
        ReadListPageAsync(null, filter);

    [HttpPost("api/app/order/query")]
    public virtual Task<PagedResultDto<OrderDto>> QueryListAsync([FromBody] GridQueryInput grid, [FromQuery] OrderListFilterDto filter) =>
        ReadListPageAsync(grid, filter);

    private async Task<PagedResultDto<OrderDto>> ReadListPageAsync(GridQueryInput? grid, OrderListFilterDto filter)
    {
        AssertHost();

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var query = dbContext.Orders.AsNoTracking()
            .Where(o => o.UserId == CurrentUser.Id!.Value);

        query = OrderServiceHelpers.ApplyFilter(query, filter);

        var definition = OrderServiceHelpers.CreateGridDefinition();
        if (grid != null) query = definition.Filter(query, grid);
        var total = await query.CountAsync();
        var (skip, take) = grid == null ? OrderServiceHelpers.NormalizePaging(filter, def: 20, cap: 100) : (grid.SkipCount, grid.MaxResultCount);
        var items = await (grid == null
            ? query.OrderByDescending(o => o.CreationTime)
            : definition.OrderBy(query, grid, "creationTime", true, x => x.Id))
            .Skip(skip)
            .Take(take)
            .ToListAsync();

        var linesByOrder = await OrderServiceHelpers.LoadAnomalyLinesBatchedAsync(dbContext, items.Select(o => o.Id));

        return new PagedResultDto<OrderDto>(total,
            items.Select(o => Map(o, linesByOrder.GetValueOrDefault(o.Id))).ToList());
    }

    public virtual async Task<List<OrderRefDto>> GetOrderRefsByBalanceTxnAsync(List<Guid> balanceTxnIds)
    {
        AssertHost();
        if (balanceTxnIds == null || balanceTxnIds.Count == 0)
        {
            return new List<OrderRefDto>();
        }

        var distinctIds = balanceTxnIds.Distinct().ToList();
        var probeIds = distinctIds.Take(200).ToList();
        if (distinctIds.Count > probeIds.Count)
        {
            Logger.LogWarning(
                "GetOrderRefsByBalanceTxnAsync 截断：入参去重后 {Total} 个 BalanceTxnId 超上限 200，超出部分不反查",
                distinctIds.Count);
        }

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var refs = await dbContext.Orders.AsNoTracking()
            .Where(o => o.UserId == CurrentUser.Id!.Value && o.BalanceTxnId != null
                        && probeIds.Contains(o.BalanceTxnId.Value))
            .Select(o => new OrderRefDto { BalanceTxnId = o.BalanceTxnId!.Value, OrderId = o.Id, OrderNo = o.OrderNo })
            .ToListAsync();
        return refs;
    }

    public virtual async Task<QuoteDto> GetQuoteAsync(Guid orderId, string payMethod)
    {
        AssertHost();

        var order = await GetOwnOrderAsync(orderId);
        var quote = await _quoteManager.GetOrCreateActiveQuoteAsync(order, ParsePayMethod(payMethod));
        return Map(quote);
    }

    [UnitOfWork(isTransactional: false)]
    public virtual async Task<StartPayResultDto> StartPayAsync(Guid orderId, string payMethod)
    {
        AssertHost();

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var order = await GetOwnOrderAsync(orderId);
        var method = ParsePayMethod(payMethod);
        await _orderPaymentManager.CheckPaymentAdmissionAsync();
        using var admission = CollectionPaymentAdmission.Begin(
            OrderingConsts.OrderBusinessType, order.Id, method.ToCollectionChannel(), method.BalanceCurrency());
        var quote = await _quoteManager.GetOrCreateActiveQuoteAsync(order, method);

        if (method == OrderingPayChannel.StripeCheckout
            && quote.ExpiresAt - _clock.Now < Quotes.QuoteManager.StripeMinimumValidity)
        {
            quote = await _quoteManager.RefreshAsync(order, method);
        }

        var result = method.IsBalance()
            ? await _orderPaymentManager.PayWithBalanceAsync(order, quote)
            : await _orderPaymentManager.StartChannelPayAsync(order, quote);

        await uow.CompleteAsync();
        return new StartPayResultDto
        {
            Outcome = result.Outcome.ToString(),
            Order = Map(result.Order, null),
            ChannelPayload = result.Collection?.ChannelPayload,
            CollectionId = result.Collection?.Id,
        };
    }

    [UnitOfWork(isTransactional: false)]
    public virtual async Task<OrderDto> CancelAsync(Guid id)
    {
        AssertHost();

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var order = await GetOwnOrderAsync(id);
        await _orderPaymentManager.CancelByUserAsync(order);
        await uow.CompleteAsync();
        return Map(await GetOwnOrderAsync(id), null);
    }

    protected virtual void AssertHost()
    {
        OrderServiceHelpers.ThrowIfNotHost(CurrentTenant.Id);
    }

    private async Task<OrdOrder> GetOwnOrderAsync(Guid id)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var order = await dbContext.Orders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == id && o.UserId == CurrentUser.Id!.Value);
        return order ?? throw new BusinessException(OrderingErrorCodes.OrderNotFound).WithData("OrderId", id);
    }

    private async Task<int> GetExpiryHoursAsync()
    {
        var raw = await _settingProvider.GetOrNullAsync(OrderingSettings.Order.ExpiryHours);
        if (!AbpAdmin.Collection.Contracts.CollectionAmounts.TryParse(raw, out var hours) || hours < 1m)
        {
            return OrderingSettings.Defaults.ExpiryHours;
        }

        return hours >= int.MaxValue ? int.MaxValue : Math.Max(1, (int)Math.Ceiling(hours));
    }

    private static OrderingPayChannel ParsePayMethod(string payMethod)
    {
        if (!Enum.TryParse<OrderingPayChannel>(payMethod, ignoreCase: true, out var method)
            || !Enum.IsDefined(typeof(OrderingPayChannel), method))
        {
            throw new BusinessException(OrderingErrorCodes.PayMethodUnavailable).WithData("Method", payMethod);
        }

        return method;
    }

    private static QuoteDto Map(OrdQuote quote)
    {
        return new QuoteDto
        {
            Id = quote.Id,
            OrderId = quote.OrderId,
            PayMethod = quote.PayMethod.ToString(),
            PayCurrency = quote.PayCurrency.ToString(),
            PayAmount = AbpAdmin.Collection.Contracts.CollectionAmounts.Format(quote.PayAmount),
            UsdCnyRate = AbpAdmin.Collection.Contracts.CollectionAmounts.Format(quote.UsdCnyRate),
            Status = quote.Status.ToString(),
            ExpiresAt = quote.ExpiresAt,
        };
    }

    internal static OrderDto Map(OrdOrder order, System.Collections.Generic.List<OrderAnomalyLineDto>? lines)
    {
        return new OrderDto
        {
            Id = order.Id,
            OrderNo = order.OrderNo,
            UserId = order.UserId,
            OrderType = order.OrderType.ToString(),
            Subject = order.Subject,
            Amount = order.Amount == null ? null : AbpAdmin.Collection.Contracts.CollectionAmounts.Format(order.Amount.Value),
            Currency = order.Currency,
            Status = order.Status.ToString(),
            PayChannel = order.PayChannel?.ToString(),
            PayAmount = order.PayAmount == null ? null : AbpAdmin.Collection.Contracts.CollectionAmounts.Format(order.PayAmount.Value),
            PayCurrency = order.PayCurrency?.ToString(),
            PayNetwork = order.PayNetwork,
            PaidAt = order.PaidAt,
            ChannelTradeNo = order.ChannelTradeNo,
            FulfilledAt = order.FulfilledAt,
            ClosedAt = order.ClosedAt,
            RefundedAmount = order.RefundedAmount == null ? null : AbpAdmin.Collection.Contracts.CollectionAmounts.Format(order.RefundedAmount.Value),
            QuoteId = order.QuoteId,
            CollectionId = order.CollectionId,
            BalanceTxnId = order.BalanceTxnId,
            ExpiresAt = order.ExpiresAt,
            CloseReason = order.CloseReason?.ToString(),
            PaymentAnomaly = order.PaymentAnomaly,
            CreationTime = order.CreationTime,
            AnomalyLines = lines,
        };
    }
}
