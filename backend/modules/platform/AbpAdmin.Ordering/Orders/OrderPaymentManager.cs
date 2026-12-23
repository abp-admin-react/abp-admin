using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Modules;
using AbpAdmin.Ordering.Data;
using AbpAdmin.Ordering.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Domain.Services;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace AbpAdmin.Ordering.Orders;

public enum StartPayOutcome
{
    ChannelCreated = 0,

    BalancePaid = 1,

    AlreadyCompleted = 2,

    Closed = 3,
}

public class StartPayResult
{
    public StartPayOutcome Outcome { get; init; }

    public AbpAdmin.Collection.Contracts.CollectionDto? Collection { get; init; }

    public OrdOrder Order { get; init; } = default!;
}

public class OrderPaymentManager : DomainService
{
    private const string CollectionMismatchNote = "Completed collection amount or currency mismatch.";
    private const string DuplicateCollectionNote = "A second completed collection arrived after the order was paid.";

    private readonly IDbContextProvider<OrderingDbContext> _dbContextProvider;
    private readonly AbpAdmin.Collection.Contracts.ICollectionIntegrationService _integrationService;
    private readonly IClock _clock;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly Volo.Abp.EventBus.Distributed.IDistributedEventBus _distributedEventBus;
    private readonly IDeploymentModuleStateReader _moduleStates;

    public OrderPaymentManager(
        IDbContextProvider<OrderingDbContext> dbContextProvider,
        AbpAdmin.Collection.Contracts.ICollectionIntegrationService integrationService,
        IClock clock,
        IUnitOfWorkManager unitOfWorkManager,
        Volo.Abp.EventBus.Distributed.IDistributedEventBus distributedEventBus,
        IDeploymentModuleStateReader moduleStates)
    {
        _dbContextProvider = dbContextProvider;
        _integrationService = integrationService;
        _clock = clock;
        _unitOfWorkManager = unitOfWorkManager;
        _distributedEventBus = distributedEventBus;
        _moduleStates = moduleStates;
    }

    internal async Task CheckPaymentAdmissionAsync()
    {
        var state = await _moduleStates.GetAsync();
        if (!state.IsEnabled(DeploymentModuleIds.Orders))
        {
            throw new BusinessException(DeploymentModuleErrorCodes.Disabled)
                .WithData("ModuleId", DeploymentModuleIds.Orders);
        }

        if (!state.IsEnabled(DeploymentModuleIds.Collection))
        {
            throw new BusinessException(DeploymentModuleErrorCodes.Disabled)
                .WithData("ModuleId", DeploymentModuleIds.Collection);
        }
    }

    public virtual async Task<StartPayResult> StartChannelPayAsync(OrdOrder order, OrdQuote quote)
    {
        AssertPayable(order, quote);
        var channel = quote.PayMethod.ToCollectionChannel()!.Value;
        var alreadyAdmitted = CollectionPaymentAdmission.Covers(
            OrderingConsts.OrderBusinessType, order.Id, channel, balanceCurrency: null);
        if (!alreadyAdmitted)
        {
            await CheckPaymentAdmissionAsync();
        }
        using var admission = alreadyAdmitted ? null : CollectionPaymentAdmission.Begin(
            OrderingConsts.OrderBusinessType, order.Id, channel, balanceCurrency: null);

        if (order.QuoteId != quote.Id && await CancelPendingCollectionAsync(order))
        {
            return new StartPayResult
            {
                Outcome = StartPayOutcome.AlreadyCompleted,
                Order = (await ReloadAsync(order.Id))!,
            };
        }

        CollectionDto created;
        try
        {
            created = await _integrationService.CreateAsync(new CreateCollectionInput
            {
                BusinessType = OrderingConsts.OrderBusinessType,
                BusinessId = order.Id,
                UserId = order.UserId,
                Channel = channel,
                Currency = quote.PayCurrency,
                Amount = CollectionAmounts.Format(quote.PayAmount),
                ExpiresAt = quote.ExpiresAt,
            }, prepared => BindPreparedCollectionAsync(order, quote, prepared));
        }
        catch (BusinessException ex) when (ex.Code == OrderingErrorCodes.InvalidOrderStatus)
        {
            var current = (await ReloadAsync(order.Id))!;
            if (current.Status != OrderStatus.PendingPayment)
            {
                return new StartPayResult
                {
                    Outcome = current.Status == OrderStatus.Closed ? StartPayOutcome.Closed : StartPayOutcome.AlreadyCompleted,
                    Order = current,
                };
            }

            throw;
        }

        if (created.Status == CollectionStatus.Completed)
        {
            await HandleCompletedCollectionAsync(order.Id, created);
        }

        var createdOrder = await ReloadAsync(order.Id)
            ?? throw new InvalidOperationException($"Order {order.Id} vanished right after channel creation.");
        return new StartPayResult
        {
            Outcome = createdOrder.Status switch
            {
                OrderStatus.Paid or OrderStatus.Fulfilled => StartPayOutcome.AlreadyCompleted,
                OrderStatus.Closed => StartPayOutcome.Closed,
                _ when created.Status == CollectionStatus.Completed => StartPayOutcome.AlreadyCompleted,
                _ => StartPayOutcome.ChannelCreated,
            },
            Collection = createdOrder.Status == OrderStatus.PendingPayment && created.Status == CollectionStatus.Pending
                ? created
                : null,
            Order = createdOrder,
        };
    }

    private async Task BindPreparedCollectionAsync(OrdOrder order, OrdQuote quote, CollectionDto prepared)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var rows = await dbContext.Orders
            .Where(o => o.Id == order.Id && o.Status == OrderStatus.PendingPayment
                && (o.CollectionId == order.CollectionId || o.CollectionId == prepared.Id))
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.PayAmount, quote.PayAmount)
                .SetProperty(o => o.PayCurrency, quote.PayCurrency)
                .SetProperty(o => o.PayChannel, quote.PayMethod)
                .SetProperty(o => o.QuoteId, quote.Id)
                .SetProperty(o => o.CollectionId, prepared.Id));

        if (rows == 0)
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderStatus).WithData("OrderId", order.Id);
        }
    }

    public virtual async Task<StartPayResult> PayWithBalanceAsync(OrdOrder order, OrdQuote quote)
    {
        AssertPayable(order, quote);
        var currency = quote.PayMethod.BalanceCurrency()!.Value;
        var alreadyAdmitted = CollectionPaymentAdmission.Covers(
            OrderingConsts.OrderBusinessType, order.Id, channel: null, currency);
        if (!alreadyAdmitted)
        {
            await CheckPaymentAdmissionAsync();
        }
        using var admission = alreadyAdmitted ? null : CollectionPaymentAdmission.Begin(
            OrderingConsts.OrderBusinessType, order.Id, channel: null, currency);

        if (await CancelPendingCollectionAsync(order))
        {
            return new StartPayResult
            {
                Outcome = StartPayOutcome.AlreadyCompleted,
                Order = (await ReloadAsync(order.Id))!,
            };
        }

        var now = _clock.Now;
        var rolledBack = false;
        using (var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
        {
            var debit = await _integrationService.DebitBalanceAsync(new AbpAdmin.Collection.Contracts.DebitBalanceInput
            {
                BusinessType = OrderingConsts.OrderBusinessType,
                BusinessId = order.Id,
                UserId = order.UserId,
                Currency = currency,
                Amount = AbpAdmin.Collection.Contracts.CollectionAmounts.Format(quote.PayAmount),
            });

            var dbContext = await _dbContextProvider.GetDbContextAsync();
            var rows = await dbContext.Orders
                .Where(o => o.Id == order.Id && o.Status == OrderStatus.PendingPayment
                    && o.CollectionId == order.CollectionId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.Status, OrderStatus.Paid)
                    .SetProperty(o => o.PaidAt, now)
                    .SetProperty(o => o.PayAmount, quote.PayAmount)
                    .SetProperty(o => o.PayCurrency, quote.PayCurrency)
                    .SetProperty(o => o.PayChannel, quote.PayMethod)
                    .SetProperty(o => o.PayNetwork, (string?)null)
                    .SetProperty(o => o.QuoteId, quote.Id)
                    .SetProperty(o => o.BalanceTxnId, debit.BalanceTxnId));

            if (rows == 0)
            {
                await uow.RollbackAsync();
                rolledBack = true;
            }
            else
            {
                await uow.CompleteAsync();
                await PublishDebitedSafelyAsync(order.Id, order.UserId, debit.BalanceTxnId, quote);
            }
        }

        if (!rolledBack)
        {
            var paid = (await ReloadAsync(order.Id))!;
            await AfterCommitAsync(order.Id, () => CancelOtherPendingCollectionsAsync(order.Id, paid.CollectionId ?? Guid.Empty));
            return new StartPayResult { Outcome = StartPayOutcome.BalancePaid, Order = paid };
        }

        var current = await ReloadAsync(order.Id);
        switch (current!.Status)
        {
            case OrderStatus.Paid when current.PayChannel == quote.PayMethod:
                return new StartPayResult { Outcome = StartPayOutcome.BalancePaid, Order = current };

            case OrderStatus.Paid:
                await AppendAnomalyAsync(current.Id, quote.PayAmount, quote.PayCurrency,
                    null, null, "Balance debit raced with another paying source; debit rolled back.");
                return new StartPayResult { Outcome = StartPayOutcome.AlreadyCompleted, Order = (await ReloadAsync(order.Id))! };

            case OrderStatus.Closed:
                return new StartPayResult { Outcome = StartPayOutcome.Closed, Order = current };

            case OrderStatus.PendingPayment when current.CollectionId != order.CollectionId:
                throw new BusinessException(CollectionErrorCodes.PendingCollectionConflict)
                    .WithData("BusinessId", order.Id);

            default:
                await AppendAnomalyAsync(order.Id, quote.PayAmount, quote.PayCurrency,
                    null, null, "Conditional pay update returned 0 rows unexpectedly; debit rolled back.");
                return new StartPayResult { Outcome = StartPayOutcome.AlreadyCompleted, Order = (await ReloadAsync(order.Id))! };
        }
    }

    public virtual async Task HandleCollectionCompletedAsync(
        Guid orderId,
        Guid collectionId,
        OrderingPayChannel sourceChannel,
        decimal amount,
        AbpAdmin.Collection.Contracts.CollectionCurrency currency,
        string? channelTradeNo,
        DateTime? completedAt = null)
    {
        using var uow = BeginPaymentHandling();
        var order = await LockOrderAsync(orderId);
        if (order == null)
        {
            Logger.LogWarning("到账事件指向不存在的订单 {OrderId}，忽略", orderId);
            return;
        }

        var paidAt = completedAt.GetValueOrDefault();
        await ApplyCollectionCompletionAsync(order, collectionId, sourceChannel, amount, currency, channelTradeNo,
            paidAt == default ? _clock.Now : paidAt);
        await uow.CompleteAsync();
    }

    public virtual Task HandleCompletedCollectionAsync(Guid orderId, CollectionDto collection) =>
        HandleCollectionCompletedAsync(orderId, collection.Id,
            OrderingPayChannelExtensions.FromCollectionChannel(collection.Channel),
            CollectionAmounts.Parse(collection.Amount), collection.Currency, collection.ChannelTradeNo, collection.CompletedAt);

    private async Task ApplyCollectionCompletionAsync(
        OrdOrder order, Guid collectionId, OrderingPayChannel sourceChannel, decimal amount,
        CollectionCurrency currency, string? channelTradeNo, DateTime completedAt)
    {
        var amountsMatch = order.PayAmount != null
            && order.PayCurrency == currency
            && order.PayAmount.Value == amount;

        switch (order.Status)
        {
            case OrderStatus.PendingPayment:
                if (!amountsMatch)
                {
                    await AppendCollectionAnomalyOnceAsync(order.Id, amount, currency, collectionId, channelTradeNo,
                        CollectionMismatchNote);
                    return;
                }

                if (order.CollectionId == collectionId)
                {
                    await MarkPaidFromChannelAsync(order.Id, collectionId, sourceChannel, channelTradeNo, completedAt);
                    return;
                }

                var marked = await MarkPaidFromChannelAsync(order.Id, collectionId, sourceChannel, channelTradeNo, completedAt);
                if (marked)
                {
                    await AfterCommitAsync(order.Id, () => CancelOtherPendingCollectionsAsync(order.Id, collectionId));
                }

                return;

            case OrderStatus.Paid:
            case OrderStatus.Fulfilled:
                if (order.BalanceTxnId == null && order.CollectionId == collectionId)
                {
                    return;
                }

                await AppendCollectionAnomalyOnceAsync(order.Id, amount, currency, collectionId, channelTradeNo,
                    DuplicateCollectionNote);
                Logger.LogWarning("订单 {OrderId} 已支付后又收到收款 {CollectionId} 的完成", order.Id, collectionId);
                return;

            case OrderStatus.Closed:
                if (order.CloseReason == OrderCloseReason.Expired && !order.PaymentAnomaly && amountsMatch)
                {
                    await ReviveFromExpiredCloseAsync(order.Id, collectionId, sourceChannel, channelTradeNo, completedAt);
                    return;
                }

                if (!amountsMatch && order.CloseReason == OrderCloseReason.Expired)
                {
                    await AppendCollectionAnomalyOnceAsync(order.Id, amount, currency, collectionId, channelTradeNo,
                        CollectionMismatchNote);
                }

                Logger.LogWarning(
                    "已关闭订单 {OrderId} 收到收款 {CollectionId} 的完成，订单保持关闭（CloseReason={CloseReason}, AmountsMatch={AmountsMatch}）",
                    order.Id, collectionId, order.CloseReason, amountsMatch);
                return;

        }
    }

    /// <summary>保留事件和回填流水的原始金额精度，超出数据库精度的非零小数不能先舍入再入账。</summary>
    public Task HandleBalanceCreditedAsync(Guid balanceTxnId, Guid userId, CollectionCurrency currency,
        string amount, DateTime creditedAt)
    {
        if (!CollectionAmounts.TryParsePositiveExact(amount, currency, out var value))
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount);
        }

        return HandleBalanceCreditedAsync(balanceTxnId, userId, currency, value, creditedAt);
    }

    public virtual async Task HandleBalanceCreditedAsync(
        Guid balanceTxnId, Guid userId, AbpAdmin.Collection.Contracts.CollectionCurrency currency, decimal amount, DateTime creditedAt)
    {
        if (balanceTxnId == Guid.Empty || userId == Guid.Empty)
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderInput);
        }
        if (currency is not (CollectionCurrency.Usdt or CollectionCurrency.Usdc) || !CollectionAmounts.IsPositiveStorageAmount(amount))
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount);
        }

        var dbContext = await _dbContextProvider.GetDbContextAsync();

        var exists = await dbContext.Orders.AnyAsync(o =>
            o.OrderType == OrderType.TopUp && o.BalanceTxnId == balanceTxnId);
        if (exists)
        {
            return;
        }

        var order = new OrdOrder(GuidGenerator.Create())
        {
            OrderNo = Services.OrderServiceHelpers.NextOrderNo(_clock),
            UserId = userId,
            OrderType = OrderType.TopUp,
            Subject = "TopUp",
            PayAmount = amount,
            PayCurrency = currency,
            PayChannel = OrderingPayChannel.ChainDeposit,
            PayNetwork = OrderingConsts.BscNetworkName,
            Status = OrderStatus.Paid,
            PaidAt = creditedAt,
            BalanceTxnId = balanceTxnId,
            Currency = currency.ToString().ToUpperInvariant(),
            CreationTime = _clock.Now,
        };

        await dbContext.Orders.AddAsync(order);
        try
        {
            await dbContext.SaveChangesAsync();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
            when (ex.InnerException is Npgsql.PostgresException pg
                  && pg.SqlState == "23505"
                  && pg.ConstraintName != null
                  && pg.ConstraintName.Contains("BalanceTxnId"))
        {
            dbContext.Entry(order).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
        }
    }

    public virtual async Task HandleBalanceDebitedAsync(
        Guid orderId, Guid balanceTxnId, decimal amount, AbpAdmin.Collection.Contracts.CollectionCurrency currency)
    {
        var order = await ReloadAsync(orderId);
        if (order == null)
        {
            Logger.LogWarning("扣款事件指向不存在的订单 {OrderId}，忽略", orderId);
            return;
        }

        if (order.Status == OrderStatus.PendingPayment)
        {
            await AppendAnomalyAsync(order.Id, amount, currency, null, null,
                "Balance debit committed but the order was not marked paid in the same unit of work.");
            Logger.LogWarning("订单 {OrderId} 收到扣款流水 {BalanceTxnId} 的完成事件但仍为待支付，已记录异常",
                orderId, balanceTxnId);
        }
    }

    public virtual async Task CancelByUserAsync(OrdOrder order)
    {
        if (order.Status != OrderStatus.PendingPayment)
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderStatus)
                .WithData("OrderId", order.Id)
                .WithData("Status", order.Status);
        }

        await CancelPendingCollectionAsync(order);

        await ClosePendingAsync(order, OrderCloseReason.UserCancel);
    }

    public virtual Task CloseExpiredAsync(OrdOrder order) =>
        ClosePendingAsync(order, OrderCloseReason.Expired);

    private async Task ClosePendingAsync(OrdOrder order, OrderCloseReason reason)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        await dbContext.Orders
            .Where(o => o.Id == order.Id && o.Status == OrderStatus.PendingPayment
                && o.CollectionId == order.CollectionId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Closed)
                .SetProperty(o => o.ClosedAt, _clock.Now)
                .SetProperty(o => o.CloseReason, reason));
    }

    public virtual async Task MarkFulfilledAsync(OrdOrder order)
    {
        if (order.OrderType != OrderType.Business)
        {
            throw new BusinessException(OrderingErrorCodes.NotAFulfillableOrder)
                .WithData("OrderId", order.Id);
        }

        if (order.Status != OrderStatus.Paid)
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderStatus)
                .WithData("OrderId", order.Id)
                .WithData("Status", order.Status);
        }

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        await dbContext.Orders
            .Where(o => o.Id == order.Id && o.Status == OrderStatus.Paid)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Fulfilled)
                .SetProperty(o => o.FulfilledAt, _clock.Now));
    }

    public virtual Task AppendAnomalyAsync(
        Guid orderId, decimal? amount, AbpAdmin.Collection.Contracts.CollectionCurrency? currency,
        Guid? collectionId, string? channelTradeNo, string note, bool markAnomaly = true) =>
        InsertPaymentDetailAsync(GuidGenerator.Create(), orderId, amount, currency, collectionId, channelTradeNo,
            note, _clock.Now, markAnomaly);

    private async Task InsertPaymentDetailAsync(
        Guid detailId, Guid orderId, decimal? amount, CollectionCurrency? currency,
        Guid? collectionId, string? channelTradeNo, string note, DateTime creationTime, bool markAnomaly)
    {
        using var uow = BeginPaymentHandling();
        var dbContext = await _dbContextProvider.GetDbContextAsync();

        await dbContext.PaymentAnomalyLines.AddAsync(new OrdPaymentAnomalyLine(detailId)
        {
            OrderId = orderId,
            Amount = amount,
            Currency = currency,
            CollectionId = collectionId,
            ChannelTradeNo = channelTradeNo,
            Note = note,
            CreationTime = creationTime,
        });

        if (markAnomaly)
        {
            await dbContext.Orders
                .Where(o => o.Id == orderId && !o.PaymentAnomaly)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.PaymentAnomaly, true));
        }

        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
    }

    private async Task AppendCollectionAnomalyOnceAsync(
        Guid orderId, decimal amount, CollectionCurrency currency, Guid collectionId, string? channelTradeNo, string note)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        if (await dbContext.PaymentAnomalyLines.AnyAsync(line =>
                line.OrderId == orderId && line.CollectionId == collectionId
                && (line.Note == CollectionMismatchNote || line.Note == DuplicateCollectionNote)))
        {
            return;
        }

        await AppendAnomalyAsync(orderId, amount, currency, collectionId, channelTradeNo, note);
    }

    public virtual async Task HandleCollectionRefundSucceededAsync(CollectionRefundSucceededEto refund)
    {
        using var uow = BeginPaymentHandling();
        var order = await LockOrderAsync(refund.BusinessId);
        if (order == null)
        {
            Logger.LogWarning("退款 {RefundId} 指向不存在的订单 {OrderId}", refund.RefundId, refund.BusinessId);
            return;
        }

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        if (!await dbContext.PaymentAnomalyLines.AnyAsync(line => line.Id == refund.RefundId))
        {
            await InsertPaymentDetailAsync(refund.RefundId, order.Id, CollectionAmounts.Parse(refund.Amount),
                refund.Currency, refund.CollectionId, refund.ChannelRefundNo,
                "Original-channel refund completed.", refund.SucceededAt, markAnomaly: false);
        }

        await uow.CompleteAsync();
    }

    public virtual async Task AppendManualRefundAsync(
        Guid orderId, decimal? amount, AbpAdmin.Collection.Contracts.CollectionCurrency? currency, string note,
        string? linkedRequestId = null)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();

        if (!string.IsNullOrWhiteSpace(linkedRequestId))
        {
            var linkedOrder = await dbContext.Orders.FirstAsync(o => o.Id == orderId);
            if (linkedOrder.BalanceTxnId == null
                || linkedOrder.PayChannel is not (OrderingPayChannel.BalanceUsdt or OrderingPayChannel.BalanceUsdc))
            {
                throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                    .WithData("LinkedRequestId", "Only a balance-paid order can link an existing wallet refund.");
            }

            if (currency.HasValue && currency != linkedOrder.PayCurrency)
            {
                throw new BusinessException(OrderingErrorCodes.InvalidOrderInput)
                    .WithData("Currency", "A linked note must use the paid asset, or omit the currency.");
            }

            await _integrationService.LinkWalletRefundNoteAsync(linkedOrder.BalanceTxnId.Value, linkedRequestId, amount);
            await AppendAnomalyAsync(orderId, amount, currency ?? linkedOrder.PayCurrency, null, linkedRequestId,
                "Wallet refund note " + linkedRequestId + ": " + note, markAnomaly: false);
            return;
        }

        if (!amount.HasValue)
        {
            await AppendAnomalyAsync(orderId, null, currency, null, null,
                "Manual refund record: " + note, markAnomaly: false);
            return;
        }

        var order = await dbContext.Orders.FirstAsync(o => o.Id == orderId);
        if (order.BalanceTxnId != null
            && order.PayChannel is OrderingPayChannel.BalanceUsdt or OrderingPayChannel.BalanceUsdc
            && currency == order.PayCurrency)
        {
            var requestId = Guid.NewGuid().ToString("N");
            var held = await _integrationService.HoldWalletRefundAsync(
                order.BalanceTxnId.Value, requestId, amount.Value);
            if (!held.Applied)
            {
                throw new BusinessException(AbpAdmin.Collection.Contracts.CollectionErrorCodes.WalletLedgerNotEnforced)
                    .WithData("BalanceTxnId", order.BalanceTxnId);
            }

            await AppendAnomalyAsync(orderId, amount, currency, null, requestId,
                "Wallet refund hold " + requestId + ": " + note, markAnomaly: false);
            return;
        }

        await AppendAnomalyAsync(orderId, amount, currency, null, null,
            "Manual refund record: " + note, markAnomaly: false);

        await dbContext.Orders
            .Where(o => o.Id == orderId)
            .ExecuteUpdateAsync(s => s.SetProperty(
                o => o.RefundedAmount,
                o => (o.RefundedAmount ?? 0m) + amount.Value));
    }

    private async Task<bool> CancelPendingCollectionAsync(OrdOrder order)
    {
        if (order.CollectionId == null)
        {
            return false;
        }

        var cancel = await _integrationService.CancelAsync(order.CollectionId.Value);
        if (cancel.Collection.Status == AbpAdmin.Collection.Contracts.CollectionStatus.Completed)
        {
            await HandleCompletedCollectionAsync(order.Id, cancel.Collection);
            return true;
        }

        if (cancel.Collection.Status == CollectionStatus.Pending)
        {
            throw new BusinessException(CollectionErrorCodes.PendingCollectionConflict)
                .WithData("BusinessId", order.Id)
                .WithData("CollectionId", cancel.Collection.Id);
        }

        return false;
    }

    private async Task PublishDebitedSafelyAsync(Guid orderId, Guid userId, Guid balanceTxnId, OrdQuote quote)
    {
        try
        {
            await _distributedEventBus.PublishAsync(new AbpAdmin.Collection.Contracts.BalanceDebitedEto
            {
                BusinessType = AbpAdmin.Ordering.OrderingConsts.OrderBusinessType,
                BusinessId = orderId,
                BalanceTxnId = balanceTxnId,
                UserId = userId,
                Currency = quote.PayCurrency,
                Amount = AbpAdmin.Collection.Contracts.CollectionAmounts.Format(quote.PayAmount),
                CompletedAt = _clock.Now,
            });
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "订单 {OrderId} 的扣款与支付状态已提交，扣款事件发布失败", orderId);
        }
    }

    private async Task AfterCommitAsync(Guid orderId, Func<Task> action)
    {
        var current = _unitOfWorkManager.Current;
        if (current == null)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "订单 {OrderId} 已支付，关闭其他待支付收款失败", orderId);
            }

            return;
        }

        current.OnCompleted(async () =>
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "订单 {OrderId} 已支付，关闭其他待支付收款失败", orderId);
            }
        });
    }

    private async Task<bool> MarkPaidFromChannelAsync(
        Guid orderId, Guid collectionId, OrderingPayChannel channel, string? channelTradeNo, DateTime completedAt)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var rows = await dbContext.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.PendingPayment)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Paid)
                .SetProperty(o => o.PaidAt, completedAt)
                .SetProperty(o => o.CollectionId, collectionId)
                .SetProperty(o => o.PayChannel, channel)
                .SetProperty(o => o.ChannelTradeNo, channelTradeNo));
        return rows > 0;
    }

    public virtual Task<bool> MarkPaidFromDebitAsync(
        Guid orderId, Guid userId, decimal amount, CollectionCurrency currency, Guid balanceTxnId)
        => ApplyDebitAsync(orderId, userId, amount, currency, balanceTxnId, reviveExpired: false);

    public virtual Task<bool> ReviveFromDebitAsync(
        Guid orderId, Guid userId, decimal amount, CollectionCurrency currency, Guid balanceTxnId)
        => ApplyDebitAsync(orderId, userId, amount, currency, balanceTxnId, reviveExpired: true);

    private async Task<bool> ApplyDebitAsync(
        Guid orderId, Guid userId, decimal amount, CollectionCurrency currency, Guid balanceTxnId, bool reviveExpired)
    {
        if (balanceTxnId == Guid.Empty || userId == Guid.Empty || !CollectionAmounts.IsPositiveStorageAmount(amount)
            || currency is not (CollectionCurrency.Usdt or CollectionCurrency.Usdc))
        {
            return false;
        }

        var db = await _dbContextProvider.GetDbContextAsync();
        var order = db.Orders.Where(o => o.Id == orderId && o.OrderType == OrderType.Business
            && o.UserId == userId && o.PayAmount == amount && o.PayCurrency == currency);
        var eligible = reviveExpired
            ? order.Where(o => o.Status == OrderStatus.Closed && o.CloseReason == OrderCloseReason.Expired && !o.PaymentAnomaly)
            : order.Where(o => o.Status == OrderStatus.PendingPayment);
        var channel = currency == CollectionCurrency.Usdc ? OrderingPayChannel.BalanceUsdc : OrderingPayChannel.BalanceUsdt;
        var rows = await eligible.ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Paid)
            .SetProperty(o => o.PaidAt, _clock.Now)
            .SetProperty(o => o.PayChannel, channel)
            .SetProperty(o => o.PayNetwork, (string?)null)
            .SetProperty(o => o.BalanceTxnId, balanceTxnId));
        return rows > 0;
    }

    private async Task ReviveFromExpiredCloseAsync(
        Guid orderId, Guid collectionId, OrderingPayChannel channel, string? channelTradeNo, DateTime completedAt)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var rows = await dbContext.Orders
            .Where(o => o.Id == orderId
                && o.Status == OrderStatus.Closed
                && o.CloseReason == OrderCloseReason.Expired
                && !o.PaymentAnomaly)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Paid)
                .SetProperty(o => o.PaidAt, completedAt)
                .SetProperty(o => o.CollectionId, collectionId)
                .SetProperty(o => o.PayChannel, channel)
                .SetProperty(o => o.ChannelTradeNo, channelTradeNo));

        if (rows == 0)
        {
            Logger.LogWarning("订单 {OrderId} 当前已不满足超时关闭后补记支付的条件，未更新状态", orderId);
        }
    }

    private async Task CancelOtherPendingCollectionsAsync(Guid orderId, Guid paidCollectionId)
    {
        var pendings = await _integrationService.ListByBusinessAsync(OrderingConsts.OrderBusinessType, orderId);
        foreach (var pending in pendings.Where(c =>
                     c.Id != paidCollectionId && c.Status == AbpAdmin.Collection.Contracts.CollectionStatus.Pending))
        {
            await _integrationService.CancelAsync(pending.Id);
        }
    }

    private static void AssertPayable(OrdOrder order, OrdQuote quote)
    {
        if (order.Status != OrderStatus.PendingPayment)
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderStatus)
                .WithData("OrderId", order.Id)
                .WithData("Status", order.Status);
        }

        if (quote.OrderId != order.Id || quote.Status != QuoteStatus.Active)
        {
            throw new BusinessException(OrderingErrorCodes.InvalidQuoteConfig)
                .WithData("OrderId", order.Id);
        }
    }

    private async Task<OrdOrder?> ReloadAsync(Guid orderId)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        return await dbContext.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId);
    }

    private IUnitOfWork BeginPaymentHandling() =>
        _unitOfWorkManager.Begin(requiresNew: _unitOfWorkManager.Current?.Options.IsTransactional != true,
            isTransactional: true);

    private async Task<OrdOrder?> LockOrderAsync(Guid orderId)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var orders = await dbContext.Orders
            .FromSql($"SELECT * FROM \"OrdOrders\" WHERE \"Id\" = {orderId} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync();
        return orders.SingleOrDefault();
    }

}
