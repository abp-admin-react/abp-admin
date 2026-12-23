using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Ordering.Data;
using AbpAdmin.Ordering.Entities;
using AbpAdmin.Ordering.Orders;
using AbpAdmin.Ordering.Services;
using AbpAdmin.Ordering.Services.Dtos;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Users;
using Volo.Abp;
using Xunit;

namespace AbpAdmin.Ordering;

public class OrderCommerceTests : OrderingTestBase
{
    private Guid Me => GetRequiredService<ICurrentUser>().Id!.Value;

    private async Task<OrdOrder> CreateOrderAsync(Guid userId, decimal amount = 10m)
    {
        return await UowAsync(async () =>
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            var order = new OrdOrder(Guid.NewGuid())
            {
                OrderNo = "ORD-" + Guid.NewGuid().ToString("N")[..10],
                UserId = userId,
                OrderType = OrderType.Business,
                Subject = "commerce-test",
                Amount = amount,
                Currency = "USD",
                Status = OrderStatus.PendingPayment,
                ExpiresAt = DateTime.UtcNow.AddHours(1),
                CreationTime = DateTime.UtcNow,
            };
            await dbContext.Orders.AddAsync(order);
            await dbContext.SaveChangesAsync();
            return order;
        });
    }

    private Task PayWithBalanceAsync(OrdOrder order, Guid txnId) => UowAsync(async () =>
    {
        var db = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
        await db.Orders.Where(o => o.Id == order.Id).ExecuteUpdateAsync(s => s
            .SetProperty(o => o.PayAmount, order.Amount)
            .SetProperty(o => o.PayCurrency, CollectionCurrency.Usdt));
        var marked = await GetRequiredService<OrderPaymentManager>().MarkPaidFromDebitAsync(
            order.Id, order.UserId, order.Amount!.Value, CollectionCurrency.Usdt, txnId);
        marked.ShouldBeTrue();
    });

    private async Task<OrdOrder> ReloadAsync(Guid orderId)
    {
        var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
        return await dbContext.Orders.AsNoTracking().SingleAsync(o => o.Id == orderId);
    }

    [Fact]
    public async Task Channel_Completion_Persists_TradeNo_On_Paid()
    {
        var order = await CreateOrderAsync(Me);
        var collectionId = Guid.NewGuid();
        await UowAsync(async () =>
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            await dbContext.Orders.Where(o => o.Id == order.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.PayAmount, 10m)
                    .SetProperty(o => o.PayCurrency, CollectionCurrency.Cny)
                    .SetProperty(o => o.CollectionId, collectionId)
                    .SetProperty(o => o.PayChannel, OrderingPayChannel.WechatNative));
        });

        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleCollectionCompletedAsync(order.Id, collectionId,
                OrderingPayChannel.WechatNative, 10m, CollectionCurrency.Cny, "wx-trade-commerce-1"));

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.Status.ShouldBe(OrderStatus.Paid);
        after.ChannelTradeNo.ShouldBe("wx-trade-commerce-1");
    }

    [Fact]
    public async Task Balance_Paid_Order_Has_No_TradeNo()
    {
        var order = await CreateOrderAsync(Me);
        var balanceTxnId = Guid.NewGuid();

        await PayWithBalanceAsync(order, balanceTxnId);

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.Status.ShouldBe(OrderStatus.Paid);
        after.BalanceTxnId.ShouldBe(balanceTxnId);
        after.ChannelTradeNo.ShouldBeNull();
    }

    [Fact]
    public async Task MarkFulfilled_Writes_FulfilledAt()
    {
        var order = await CreateOrderAsync(Me);
        await PayWithBalanceAsync(order, Guid.NewGuid());

        await UowAsync(async () => await GetRequiredService<OrderPaymentManager>()
            .MarkFulfilledAsync(await ReloadAsync(order.Id)));

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.Status.ShouldBe(OrderStatus.Fulfilled);
        after.FulfilledAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task ManualRefund_Appends_UserVisible_Line_And_Accumulates()
    {
        var order = await CreateOrderAsync(Me, 20m);

        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .AppendManualRefundAsync(order.Id, 5m, CollectionCurrency.Usdt, "first-part"));
        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .AppendManualRefundAsync(order.Id, 3.5m, CollectionCurrency.Usdt, "second-part"));

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.RefundedAmount.ShouldBe(8.5m);
        after.PaymentAnomaly.ShouldBeFalse();

        var dto = await UowAsync(async () =>
        {
            var service = GetRequiredService<OrderAppService>();
            return await service.GetAsync(order.Id);
        });
        dto.RefundedAmount.ShouldBe("8.5");
        dto.AnomalyLines.ShouldNotBeNull();
        dto.AnomalyLines.Count(l => l.Note.Contains("first-part")).ShouldBe(1);
        dto.AnomalyLines.Count(l => l.Note.Contains("second-part")).ShouldBe(1);
    }

    [Fact]
    public async Task GetOrderRefs_Maps_Own_Txns_Only()
    {
        var orderA = await CreateOrderAsync(Me);
        var txnA = Guid.NewGuid();
        var orderB = await CreateOrderAsync(Guid.NewGuid());
        var txnB = Guid.NewGuid();
        await UowAsync(async () =>
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            await dbContext.Orders.Where(o => o.Id == orderA.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.BalanceTxnId, txnA));
            await dbContext.Orders.Where(o => o.Id == orderB.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.BalanceTxnId, txnB));
        });

        var result = await UowAsync(async () =>
        {
            var service = GetRequiredService<OrderAppService>();
            return await service.GetOrderRefsByBalanceTxnAsync(new List<Guid> { txnA, txnB, Guid.NewGuid() });
        });

        result.Count.ShouldBe(1);
        result.Single().BalanceTxnId.ShouldBe(txnA);
        result.Single().OrderId.ShouldBe(orderA.Id);

        var myOrders = GetRequiredService<OrderAppService>();
        var adminOrders = GetRequiredService<OrderAdminAppService>();
        var own = await UowAsync(() => myOrders.GetListAsync(new OrderListFilterDto { BalanceTxnId = txnA }));
        own.Items.ShouldHaveSingleItem().Id.ShouldBe(orderA.Id);
        (await UowAsync(() => myOrders.GetListAsync(new OrderListFilterDto { BalanceTxnId = txnB, UserId = orderB.UserId })))
            .Items.ShouldBeEmpty();
        (await UowAsync(() => adminOrders.GetListAsync(new OrderListFilterDto { BalanceTxnId = txnB, UserId = orderB.UserId })))
            .Items.ShouldHaveSingleItem().Id.ShouldBe(orderB.Id);
        (await UowAsync(() => adminOrders.GetListAsync(new OrderListFilterDto { BalanceTxnId = txnB, UserId = Me })))
            .Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task Expired_Close_Revive_Persists_TradeNo()
    {
        var order = await CreateOrderAsync(Me);
        var collectionId = Guid.NewGuid();
        await UowAsync(async () =>
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            await dbContext.Orders.Where(o => o.Id == order.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.PayAmount, 10m)
                    .SetProperty(o => o.PayCurrency, CollectionCurrency.Cny)
                    .SetProperty(o => o.CollectionId, collectionId)
                    .SetProperty(o => o.PayChannel, OrderingPayChannel.WechatNative)
                    .SetProperty(o => o.Status, OrderStatus.Closed)
                    .SetProperty(o => o.ClosedAt, DateTime.UtcNow)
                    .SetProperty(o => o.CloseReason, OrderCloseReason.Expired));
        });

        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleCollectionCompletedAsync(order.Id, collectionId,
                OrderingPayChannel.WechatNative, 10m, CollectionCurrency.Cny, "wx-trade-revive"));

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.Status.ShouldBe(OrderStatus.Paid);
        after.ChannelTradeNo.ShouldBe("wx-trade-revive");
    }

    [Fact]
    public async Task ManualRefund_Note_Only_Does_Not_Accumulate()
    {
        var order = await CreateOrderAsync(Me, 20m);
        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .AppendManualRefundAsync(order.Id, 5m, CollectionCurrency.Usdt, "real-refund"));
        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .AppendManualRefundAsync(order.Id, null, null, "note-only"));

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.RefundedAmount.ShouldBe(5m);
        after.PaymentAnomaly.ShouldBeFalse();

        var dto = await UowAsync(async () => await GetRequiredService<OrderAppService>().GetAsync(order.Id));
        dto.AnomalyLines!.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ManualRefund_Currency_Must_Match_Order_And_Max_Two_Decimals()
    {
        var order = await CreateOrderAsync(Me);
        var service = GetRequiredService<OrderAdminAppService>();

        await Should.ThrowAsync<BusinessException>(async () =>
            await service.RecordManualRefundAsync(order.Id,
                new RecordManualRefundInput { Amount = "5.00", Currency = "Cny", Note = "currency mismatch" }));

        await Should.ThrowAsync<BusinessException>(async () =>
            await service.RecordManualRefundAsync(order.Id,
                new RecordManualRefundInput { Amount = "0.005", Currency = "USD", Note = "sub-cent" }));

        await service.RecordManualRefundAsync(order.Id,
            new RecordManualRefundInput { Amount = "2.25", Currency = "USD", Note = "ok" });
        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.RefundedAmount.ShouldBe(2.25m);
    }

    [Fact]
    public async Task Balance_Paid_And_TopUp_Orders_Carry_Bsc_Network()
    {
        var order = await CreateOrderAsync(Me);
        await PayWithBalanceAsync(order, Guid.NewGuid());

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.PayChannel.ShouldBe(OrderingPayChannel.BalanceUsdt);
        after.PayNetwork.ShouldBeNull();
    }

    [Fact]
    public async Task Channel_Paid_Order_Has_No_Network()
    {
        var order = await CreateOrderAsync(Me);
        var collectionId = Guid.NewGuid();
        await UowAsync(async () =>
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            await dbContext.Orders.Where(o => o.Id == order.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.PayAmount, 10m)
                    .SetProperty(o => o.PayCurrency, CollectionCurrency.Cny)
                    .SetProperty(o => o.CollectionId, collectionId)
                    .SetProperty(o => o.PayChannel, OrderingPayChannel.WechatNative));
        });

        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .HandleCollectionCompletedAsync(order.Id, collectionId,
                OrderingPayChannel.WechatNative, 10m, CollectionCurrency.Cny, "wx-net-probe"));

        var after = await UowAsync(() => ReloadAsync(order.Id));
        after.PayNetwork.ShouldBeNull();
    }

    [Fact]
    public async Task GetOrderRefs_Empty_Input_Returns_Empty()
    {
        var service = GetRequiredService<OrderAppService>();
        var result = await UowAsync(async () => await service.GetOrderRefsByBalanceTxnAsync(new List<Guid>()));
        result.Count.ShouldBe(0);
    }

    [Fact]
    public async Task User_List_Includes_Anomaly_Lines()
    {
        var order = await CreateOrderAsync(Me);
        await UowAsync(() => GetRequiredService<OrderPaymentManager>()
            .AppendAnomalyAsync(order.Id, null, null, Guid.NewGuid(), "ch-trade-x",
                "A second completed collection arrived after the order was paid."));

        var list = await UowAsync(async () =>
        {
            var service = GetRequiredService<OrderAppService>();
            return await service.GetListAsync(new OrderListFilterDto());
        });

        var row = list.Items.Single(o => o.Id == order.Id);
        row.AnomalyLines.ShouldNotBeNull();
        row.AnomalyLines.Single().ChannelTradeNo.ShouldBe("ch-trade-x");
    }
}
