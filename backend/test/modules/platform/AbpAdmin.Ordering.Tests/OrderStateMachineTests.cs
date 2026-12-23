using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Ordering.Data;
using AbpAdmin.Ordering.Entities;
using AbpAdmin.Ordering.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Ordering;

public class OrderStateMachineTests : OrderingStubTestBase
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task StartChannelPay_Writes_Quote_Fields_And_Creates_Collection()
    {
        var manager = GetRequiredService<OrderPaymentManager>();
        var quoteManager = GetRequiredService<Quotes.QuoteManager>();

        var result = await UowAsync(async () =>
        {
            var order = await CreateBusinessOrderAsync();
            var quote = await quoteManager.GetOrCreateActiveQuoteAsync(order, OrderingPayChannel.WechatNative);
            return await manager.StartChannelPayAsync(order, quote);
        });

        result.Outcome.ShouldBe(StartPayOutcome.ChannelCreated);
        result.Collection.ShouldNotBeNull();
        result.Collection.ChannelPayload.ShouldNotBeNullOrEmpty();
        Stub.CreateCallCount.ShouldBe(1);

        var current = await UowAsync(() => ReloadAsync(result.Order.Id));
        current.Status.ShouldBe(OrderStatus.PendingPayment);
        current.PayChannel.ShouldBe(OrderingPayChannel.WechatNative);
        current.PayCurrency.ShouldBe(CollectionCurrency.Cny);
        current.PayAmount.ShouldNotBeNull();
        current.CollectionId.ShouldBe(result.Collection.Id);
    }

    [Fact]
    public async Task Matching_Completion_Marks_Paid_With_Attribution()
    {
        var order = await PrepareWechatPaidCandidateAsync();
        var current = await UowAsync(() => ReloadAsync(order.Id));
        var pay = current.PayAmount!.Value;
        var collectionId = current.CollectionId!.Value;

        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleCollectionCompletedAsync(order.Id, collectionId,
                OrderingPayChannel.WechatNative, pay, CollectionCurrency.Cny, "wx-trade-1"));

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.Status.ShouldBe(OrderStatus.Paid);
        after.PaidAt.ShouldNotBeNull();
        after.CollectionId.ShouldBe(collectionId);
    }

    [Fact]
    public async Task Completion_Before_Channel_Create_Returns_Uses_Prepared_Quote()
    {
        var manager = GetRequiredService<OrderPaymentManager>();
        var order = await UowAsync(() => CreateBusinessOrderAsync());
        var quote = await UowAsync(() => GetRequiredService<Quotes.QuoteManager>()
            .GetOrCreateActiveQuoteAsync(order, OrderingPayChannel.WechatNative));
        Stub.OnChannelCreate = async collection =>
        {
            using var callbackScope = ServiceProvider.CreateScope();
            using var callbackUow = callbackScope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>()
                .Begin(requiresNew: true, isTransactional: true);
            var callback = callbackScope.ServiceProvider.GetRequiredService<Handlers.CollectionCompletedEventHandler>();
            await callback.HandleEventAsync(new CollectionCompletedEto
            {
                CollectionId = collection.Id,
                BusinessId = order.Id,
                BusinessType = OrderingConsts.OrderBusinessType,
                UserId = order.UserId,
                Channel = collection.Channel,
                Currency = collection.Currency,
                Amount = collection.Amount,
                ChannelTradeNo = "wx-early",
                CompletedAt = DateTime.UtcNow,
            });
            await callbackUow.CompleteAsync();
        };

        var result = await UowAsync(() => manager.StartChannelPayAsync(order, quote));

        result.Outcome.ShouldBe(StartPayOutcome.AlreadyCompleted);
        result.Collection.ShouldBeNull();
        result.Order.Status.ShouldBe(OrderStatus.Paid);
        result.Order.QuoteId.ShouldBe(quote.Id);
        result.Order.ChannelTradeNo.ShouldBe("wx-early");
        (await UowAsync(() => AnomalyLinesAsync(order.Id))).ShouldBeEmpty();
    }

    [Fact]
    public async Task Same_Source_ReDelivery_Does_Not_Change_State()
    {
        var order = await MarkPaidViaWechatAsync();
        var first = await UowAsync(() => ReloadAsync(order.Id));

        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleCollectionCompletedAsync(order.Id, first.CollectionId!.Value,
                OrderingPayChannel.WechatNative, first.PayAmount!.Value, CollectionCurrency.Cny, "wx-trade-1"));

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.PaidAt.ShouldBe(first.PaidAt);
    }

    [Fact]
    public async Task Mismatched_Amount_Only_Appends_Anomaly_Order_Stays_Pending()
    {
        var order = await PrepareWechatPaidCandidateAsync();
        var current = await UowAsync(() => ReloadAsync(order.Id));
        var pay = current.PayAmount!.Value;

        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleCollectionCompletedAsync(order.Id, Guid.NewGuid(),
                OrderingPayChannel.WechatNative, pay + 10m, CollectionCurrency.Cny, "wx-bad"));

        var mid = await UowAsync(() => ReloadAsync(order.Id));
        mid.Status.ShouldBe(OrderStatus.PendingPayment);
        mid.PaymentAnomaly.ShouldBeTrue();
        (await UowAsync(() => AnomalyLinesAsync(order.Id))).Count.ShouldBe(1);

        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleCollectionCompletedAsync(order.Id, mid.CollectionId!.Value,
                OrderingPayChannel.WechatNative, pay, CollectionCurrency.Cny, "wx-good"));
        (await UowAsync(() => ReloadAsync(order.Id))).Status.ShouldBe(OrderStatus.Paid);
    }

    [Fact]
    public async Task Second_Arrival_After_Paid_Appends_Line_Does_Not_Overwrite()
    {
        var order = await MarkPaidViaWechatAsync();

        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleCollectionCompletedAsync(order.Id, Guid.NewGuid(),
                OrderingPayChannel.AlipayPrecreate, 100m, CollectionCurrency.Cny, "ali-2"));
        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleCollectionCompletedAsync(order.Id, Guid.NewGuid(),
                OrderingPayChannel.StripeCheckout, 200m, CollectionCurrency.Usd, "stripe-3"));

        var lines = await UowAsync(() => AnomalyLinesAsync(order.Id));
        lines.Count.ShouldBe(2);
        (await UowAsync(() => ReloadAsync(order.Id))).Status.ShouldBe(OrderStatus.Paid);
    }

    [Fact]
    public async Task Concurrent_Redeliveries_Of_Second_Collection_Append_One_Detail()
    {
        var order = await MarkPaidViaWechatAsync();
        var collectionId = Guid.NewGuid();
        var manager = GetRequiredService<OrderPaymentManager>();

        Task DeliverAsync() => UowAsync(() => manager.HandleCollectionCompletedAsync(
            order.Id, collectionId, OrderingPayChannel.AlipayPrecreate, 20m, CollectionCurrency.Cny, "ali-duplicate"));
        await Task.WhenAll(DeliverAsync(), DeliverAsync());

        var details = await UowAsync(() => AnomalyLinesAsync(order.Id));
        details.Single().CollectionId.ShouldBe(collectionId);
    }

    [Fact]
    public async Task Refund_Event_Redelivery_Records_Real_Currency_Without_Changing_Manual_Total()
    {
        var order = await MarkPaidViaWechatAsync();
        var refund = new CollectionRefundSucceededEto
        {
            RefundId = Guid.NewGuid(),
            CollectionId = order.CollectionId!.Value,
            BusinessId = order.Id,
            BusinessType = OrderingConsts.OrderBusinessType,
            Channel = CollectionChannel.WechatNative,
            Currency = CollectionCurrency.Cny,
            Amount = "3.45",
            ChannelRefundNo = "wx-refund",
            SucceededAt = DateTime.UtcNow,
        };
        var handler = GetRequiredService<Handlers.CollectionRefundSucceededEventHandler>();
        await Task.WhenAll(UowAsync(() => handler.HandleEventAsync(refund)), UowAsync(() => handler.HandleEventAsync(refund)));

        var detail = (await UowAsync(() => AnomalyLinesAsync(order.Id))).Single();
        detail.Id.ShouldBe(refund.RefundId);
        detail.Amount.ShouldBe(3.45m);
        detail.Currency.ShouldBe(CollectionCurrency.Cny);
        detail.ChannelTradeNo.ShouldBe("wx-refund");
        var current = await UowAsync(() => ReloadAsync(order.Id));
        current.RefundedAmount.ShouldBeNull();
        current.PaymentAnomaly.ShouldBeFalse();
    }

    [Fact]
    public async Task Late_Other_Channel_Becomes_Paying_Source()
    {
        var order = await PrepareWechatPaidCandidateAsync();
        var current = await UowAsync(() => ReloadAsync(order.Id));
        var pay = current.PayAmount!.Value;

        var late = Guid.NewGuid();
        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleCollectionCompletedAsync(order.Id, late,
                OrderingPayChannel.AlipayPrecreate, pay, CollectionCurrency.Cny, "ali-late"));

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.Status.ShouldBe(OrderStatus.Paid);
        after.CollectionId.ShouldBe(late);
        after.PayChannel.ShouldBe(OrderingPayChannel.AlipayPrecreate);
    }

    [Fact]
    public async Task User_Cancel_Then_Arrival_Only_Warns()
    {
        var order = await PrepareWechatPaidCandidateAsync();
        var current = await UowAsync(() => ReloadAsync(order.Id));
        var pay = current.PayAmount!.Value;
        var manager = GetRequiredService<OrderPaymentManager>();

        await UowAsync(() => manager.CancelByUserAsync(current));

        await UowAsync(() => manager.HandleCollectionCompletedAsync(order.Id, Guid.NewGuid(),
            OrderingPayChannel.WechatNative, pay, CollectionCurrency.Cny, "wx-late"));

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.Status.ShouldBe(OrderStatus.Closed);
        after.CloseReason.ShouldBe(OrderCloseReason.UserCancel);
        (await UowAsync(() => AnomalyLinesAsync(order.Id))).Count.ShouldBe(0);
    }

    [Fact]
    public async Task Expired_Close_With_Matching_Arrival_Revives()
    {
        var order = await PrepareWechatPaidCandidateAsync();
        var current = await UowAsync(() => ReloadAsync(order.Id));
        var manager = GetRequiredService<OrderPaymentManager>();

        await UowAsync(() => manager.CloseExpiredAsync(current));

        await UowAsync(() => manager.HandleCollectionCompletedAsync(order.Id, current.CollectionId!.Value,
            OrderingPayChannel.WechatNative, current.PayAmount!.Value, CollectionCurrency.Cny, "wx-1"));

        var revived = await UowAsync(() => ReloadAsync(order.Id));
        revived.Status.ShouldBe(OrderStatus.Paid);
        revived.CollectionId.ShouldBe(current.CollectionId);
        revived.ClosedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Expired_Close_With_Anomaly_Does_Not_Revive()
    {
        var order = await PrepareWechatPaidCandidateAsync();
        var current = await UowAsync(() => ReloadAsync(order.Id));
        var pay = current.PayAmount!.Value;
        var manager = GetRequiredService<OrderPaymentManager>();

        await UowAsync(() => manager.HandleCollectionCompletedAsync(order.Id, Guid.NewGuid(),
            OrderingPayChannel.WechatNative, pay + 1m, CollectionCurrency.Cny, "wx-bad"));
        var closed = await UowAsync(() => ReloadAsync(order.Id));
        await UowAsync(() => manager.CloseExpiredAsync(closed));
        await UowAsync(() => manager.HandleCollectionCompletedAsync(order.Id, Guid.NewGuid(),
            OrderingPayChannel.WechatNative, pay, CollectionCurrency.Cny, "wx-good"));

        (await UowAsync(() => ReloadAsync(order.Id))).Status.ShouldBe(OrderStatus.Closed);
    }

    [Fact]
    public async Task Channel_Swap_Cancels_Old_And_Creates_New_Without_Closing_Order()
    {
        var order = await PrepareWechatPaidCandidateAsync();
        var manager = GetRequiredService<OrderPaymentManager>();
        var quoteManager = GetRequiredService<Quotes.QuoteManager>();

        var result = await UowAsync(async () =>
        {
            var fresh = await ReloadAsync(order.Id);
            var quote = await quoteManager.GetOrCreateActiveQuoteAsync(fresh, OrderingPayChannel.AlipayPrecreate);
            return await manager.StartChannelPayAsync(fresh, quote);
        });

        result.Outcome.ShouldBe(StartPayOutcome.ChannelCreated);
        Stub.CancelCallCount.ShouldBe(1);
        Stub.CreateCallCount.ShouldBe(2);

        var current = await UowAsync(() => ReloadAsync(order.Id));
        current.Status.ShouldBe(OrderStatus.PendingPayment);
        current.PayChannel.ShouldBe(OrderingPayChannel.AlipayPrecreate);
        current.CollectionId.ShouldBe(result.Collection!.Id);
    }

    [Fact]
    public async Task Unknown_Close_Blocks_Channel_Swap_And_Balance_Debit()
    {
        var order = await PrepareWechatPaidCandidateAsync();
        Stub.CancelOutcomes[order.CollectionId!.Value] = CollectionStatus.Pending;
        var manager = GetRequiredService<OrderPaymentManager>();
        var quoteManager = GetRequiredService<Quotes.QuoteManager>();
        var alipay = await UowAsync(() => quoteManager.GetOrCreateActiveQuoteAsync(order, OrderingPayChannel.AlipayPrecreate));
        var balance = await UowAsync(() => quoteManager.GetOrCreateActiveQuoteAsync(order, OrderingPayChannel.BalanceUsdt));

        (await Should.ThrowAsync<Volo.Abp.BusinessException>(() => UowAsync(() => manager.StartChannelPayAsync(order, alipay))))
            .Code.ShouldBe(CollectionErrorCodes.PendingCollectionConflict);
        (await Should.ThrowAsync<Volo.Abp.BusinessException>(() => UowAsync(() => manager.PayWithBalanceAsync(order, balance))))
            .Code.ShouldBe(CollectionErrorCodes.PendingCollectionConflict);

        Stub.CreateCallCount.ShouldBe(1);
        Stub.DebitCallCount.ShouldBe(0);
        (await UowAsync(() => ReloadAsync(order.Id))).CollectionId.ShouldBe(order.CollectionId);
    }

    [Fact]
    public async Task Cancel_Returning_Completed_Marks_Paid_No_New_Collection_No_Debit()
    {
        var order = await PrepareWechatPaidCandidateAsync();
        var current = await UowAsync(() => ReloadAsync(order.Id));
        var pay = current.PayAmount!.Value;

        Stub.CancelOutcomes[current.CollectionId!.Value] = CollectionStatus.Completed;
        var dto = await Stub.GetAsync(current.CollectionId.Value);
        dto.ShouldNotBeNull();
        dto.Amount = CollectionAmounts.Format(pay);
        dto.Currency = CollectionCurrency.Cny;
        dto.Channel = CollectionChannel.WechatNative;

        var createsBefore = Stub.CreateCallCount;
        var manager = GetRequiredService<OrderPaymentManager>();
        var quoteManager = GetRequiredService<Quotes.QuoteManager>();

        var result = await UowAsync(async () =>
        {
            var fresh = await ReloadAsync(order.Id);
            var quote = await quoteManager.GetOrCreateActiveQuoteAsync(fresh, OrderingPayChannel.AlipayPrecreate);
            return await manager.StartChannelPayAsync(fresh, quote);
        });

        result.Outcome.ShouldBe(StartPayOutcome.AlreadyCompleted);
        Stub.CreateCallCount.ShouldBe(createsBefore);
        Stub.DebitCallCount.ShouldBe(0);
        (await UowAsync(() => ReloadAsync(order.Id))).Status.ShouldBe(OrderStatus.Paid);
    }

    [Fact]
    public async Task Balance_Pay_Marks_Paid_With_Txn_Attribution()
    {
        var manager = GetRequiredService<OrderPaymentManager>();
        var quoteManager = GetRequiredService<Quotes.QuoteManager>();

        var result = await UowAsync(async () =>
        {
            var order = await CreateBusinessOrderAsync();
            var quote = await quoteManager.GetOrCreateActiveQuoteAsync(order, OrderingPayChannel.BalanceUsdt);
            return await manager.PayWithBalanceAsync(order, quote);
        });

        result.Outcome.ShouldBe(StartPayOutcome.BalancePaid);
        Stub.DebitCallCount.ShouldBe(1);

        var current = await UowAsync(() => ReloadAsync(result.Order.Id));
        current.Status.ShouldBe(OrderStatus.Paid);
        current.BalanceTxnId.ShouldNotBeNull();
        current.PayChannel.ShouldBe(OrderingPayChannel.BalanceUsdt);
        current.PayCurrency.ShouldBe(CollectionCurrency.Usdt);
        current.PayNetwork.ShouldBeNull();
    }

    [Fact]
    public async Task Balance_Pay_Rolls_Back_When_Order_Already_Closed()
    {
        var manager = GetRequiredService<OrderPaymentManager>();
        var quoteManager = GetRequiredService<Quotes.QuoteManager>();

        var stale = await UowAsync(() => CreateBusinessOrderAsync());
        var quote = await UowAsync(() => quoteManager.GetOrCreateActiveQuoteAsync(stale, OrderingPayChannel.BalanceUsdt));

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            await dbContext.Orders.Where(o => o.Id == stale.Id && o.Status == OrderStatus.PendingPayment)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.Status, OrderStatus.Closed)
                    .SetProperty(o => o.CloseReason, OrderCloseReason.Expired));
            await uow.CompleteAsync();
        }

        var result = await UowAsync(() => manager.PayWithBalanceAsync(stale, quote));

        result.Outcome.ShouldBe(StartPayOutcome.Closed);
        var current = await UowAsync(() => ReloadAsync(stale.Id));
        current.Status.ShouldBe(OrderStatus.Closed);
        current.BalanceTxnId.ShouldBeNull();
    }

    [Fact]
    public async Task Balance_Credited_Inserts_TopUp_Order_Idempotently()
    {
        var manager = GetRequiredService<OrderPaymentManager>();
        var txnId = Guid.NewGuid();

        await UowAsync(() => manager.HandleBalanceCreditedAsync(txnId, UserId, CollectionCurrency.Usdt, 12.5m, DateTime.UtcNow));
        await UowAsync(() => manager.HandleBalanceCreditedAsync(txnId, UserId, CollectionCurrency.Usdt, 12.5m, DateTime.UtcNow));

        var topups = await UowAsync(async () =>
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            return await dbContext.Orders.IgnoreQueryFilters()
                .Where(o => o.OrderType == OrderType.TopUp && o.BalanceTxnId == txnId)
                .ToListAsync();
        });
        topups.Count.ShouldBe(1);
        topups[0].Status.ShouldBe(OrderStatus.Paid);
        topups[0].PayAmount.ShouldBe(12.5m);
        topups[0].PayCurrency.ShouldBe(CollectionCurrency.Usdt);
    }

    [Fact]
    public async Task TopUp_Requires_Valid_Identities_And_Exact_Positive_Stablecoin()
    {
        var manager = GetRequiredService<OrderPaymentManager>();
        var txn = Guid.NewGuid();
        var now = DateTime.UtcNow;
        foreach (var (reference, owner, amount, currency) in new[]
        {
            (Guid.Empty, UserId, 1m, CollectionCurrency.Usdt),
            (txn, Guid.Empty, 1m, CollectionCurrency.Usdt),
            (txn, UserId, 1m, CollectionCurrency.Cny),
            (txn, UserId, 0m, CollectionCurrency.Usdc),
            (txn, UserId, -1m, CollectionCurrency.Usdc),
            (txn, UserId, 10_000_000_000m, CollectionCurrency.Usdt),
            (txn, UserId, 0.0000000000000000001m, CollectionCurrency.Usdt)
        })
        {
            await Should.ThrowAsync<BusinessException>(() => UowAsync(() =>
                manager.HandleBalanceCreditedAsync(reference, owner, currency, amount, now)));
        }
        await Should.ThrowAsync<BusinessException>(() => UowAsync(() =>
            manager.HandleBalanceCreditedAsync(txn, UserId, CollectionCurrency.Usdt, "1.0000000000000000001", now)));
        await UowAsync(async () =>
        {
            var db = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            (await db.Orders.CountAsync(o => o.OrderType == OrderType.TopUp)).ShouldBe(0);
        });
    }

    [Fact]
    public async Task Balance_Debit_While_Still_Pending_Records_Anomaly_Only()
    {
        var order = await PrepareWechatPaidCandidateAsync();

        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleBalanceDebitedAsync(order.Id, Guid.NewGuid(), 50m, CollectionCurrency.Usdt));

        var current = await UowAsync(() => ReloadAsync(order.Id));
        current.Status.ShouldBe(OrderStatus.PendingPayment);
        current.PaymentAnomaly.ShouldBeTrue();
    }


    [Fact]
    public async Task Concurrent_Balance_Pay_Marks_Paid_Exactly_Once()
    {
        var order = await UowAsync(() => CreateBusinessOrderAsync());
        var manager = GetRequiredService<OrderPaymentManager>();
        var quote = await UowAsync(() => GetRequiredService<Quotes.QuoteManager>()
            .GetOrCreateActiveQuoteAsync(order, OrderingPayChannel.BalanceUsdt));

        var results = await Task.WhenAll(
            UowAsync(() => manager.PayWithBalanceAsync(order, quote)),
            UowAsync(() => manager.PayWithBalanceAsync(order, quote)));

        results.All(r => r.Outcome == StartPayOutcome.BalancePaid).ShouldBeTrue(
            "后到者按归因相同当作成功（计划第 3.2 节），两个调用都不该失败");

        var current = await UowAsync(() => ReloadAsync(order.Id));
        current.Status.ShouldBe(OrderStatus.Paid);
        current.PayChannel.ShouldBe(OrderingPayChannel.BalanceUsdt);
        current.BalanceTxnId.ShouldNotBeNull();
        (await UowAsync(() => AnomalyLinesAsync(order.Id))).Count.ShouldBe(0);
    }

    [Fact]
    public async Task Balance_Paid_Order_Late_Channel_Completion_Records_Anomaly()
    {
        var order = await PrepareWechatPaidCandidateAsync();
        var current = await UowAsync(() => ReloadAsync(order.Id));
        var pay = current.PayAmount!.Value;
        var manager = GetRequiredService<OrderPaymentManager>();

        var balanceQuote = await UowAsync(() => GetRequiredService<Quotes.QuoteManager>()
            .GetOrCreateActiveQuoteAsync(current, OrderingPayChannel.BalanceUsdt));
        await UowAsync(() => manager.PayWithBalanceAsync(current, balanceQuote));

        await UowAsync(() => manager.HandleCollectionCompletedAsync(
            order.Id, current.CollectionId!.Value, OrderingPayChannel.WechatNative,
            pay, CollectionCurrency.Cny, "wx-late"));

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.Status.ShouldBe(OrderStatus.Paid);
        after.PaymentAnomaly.ShouldBeTrue();
        (await UowAsync(() => AnomalyLinesAsync(order.Id))).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Event_Handler_Ignores_Non_Order_BusinessType()
    {
        var order = await PrepareWechatPaidCandidateAsync();
        var handler = GetRequiredService<Handlers.CollectionCompletedEventHandler>();

        await UowAsync(() => handler.HandleEventAsync(new CollectionCompletedEto
        {
            CollectionId = Guid.NewGuid(),
            CollectionNo = "STUB-OTHER",
            BusinessType = CollectionBusinessTypes.TopUp,
            BusinessId = order.Id,
            UserId = UserId,
            Channel = CollectionChannel.WechatNative,
            Currency = CollectionCurrency.Cny,
            Amount = "1.00",
            CompletedAt = DateTime.UtcNow,
        }));

        (await UowAsync(() => ReloadAsync(order.Id))).Status.ShouldBe(OrderStatus.PendingPayment);
        (await UowAsync(() => AnomalyLinesAsync(order.Id))).Count.ShouldBe(0);
    }

    private async Task<OrdOrder> CreateBusinessOrderAsync(decimal amount = 10m)
    {
        var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
        var order = new OrdOrder(Guid.NewGuid())
        {
            OrderNo = "ORD-" + Guid.NewGuid().ToString("N")[..10],
            UserId = UserId,
            OrderType = OrderType.Business,
            Subject = "state-machine-test",
            Amount = amount,
            Currency = "USD",
            Status = OrderStatus.PendingPayment,
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            CreationTime = DateTime.UtcNow,
        };
        await dbContext.Orders.AddAsync(order);
        await dbContext.SaveChangesAsync();
        return order;
    }

    private async Task<OrdOrder> PrepareWechatPaidCandidateAsync()
    {
        var manager = GetRequiredService<OrderPaymentManager>();
        var quoteManager = GetRequiredService<Quotes.QuoteManager>();

        return await UowAsync(async () =>
        {
            var order = await CreateBusinessOrderAsync();
            var quote = await quoteManager.GetOrCreateActiveQuoteAsync(order, OrderingPayChannel.WechatNative);
            await manager.StartChannelPayAsync(order, quote);
            return await ReloadAsync(order.Id);
        });
    }

    private async Task<OrdOrder> MarkPaidViaWechatAsync()
    {
        var candidate = await PrepareWechatPaidCandidateAsync();
        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleCollectionCompletedAsync(candidate.Id, candidate.CollectionId!.Value,
                OrderingPayChannel.WechatNative, candidate.PayAmount!.Value, CollectionCurrency.Cny, "wx-trade-1"));
        return candidate;
    }

    private async Task<OrdOrder> ReloadAsync(Guid orderId)
    {
        var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
        return await dbContext.Orders.AsNoTracking().IgnoreQueryFilters()
            .FirstAsync(o => o.Id == orderId);
    }

    private async Task<System.Collections.Generic.List<OrdPaymentAnomalyLine>> AnomalyLinesAsync(Guid orderId)
    {
        var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
        return await dbContext.PaymentAnomalyLines.AsNoTracking()
            .Where(l => l.OrderId == orderId)
            .ToListAsync();
    }
}
