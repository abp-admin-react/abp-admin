using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Modules;
using AbpAdmin.Ordering.Data;
using AbpAdmin.Ordering.Orders;
using AbpAdmin.Ordering.Quotes;
using AbpAdmin.Ordering.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Ordering;

public class OrderAppServiceTests : OrderingStubTestBase
{
    [Theory]
    [InlineData("AlipayPrecreate")]
    [InlineData("BalanceUsdt")]
    public async Task Paused_Collection_Does_Not_Change_Quote_Or_Cancel_Previous_Attempt(string paymentMethod)
    {
        var service = GetRequiredService<OrderAppService>();
        var orderId = await CreateBusinessOrderAsync(service);
        var original = await service.StartPayAsync(orderId, "WechatNative");
        var states = GetRequiredService<IDeploymentModuleStateReader>();
        states.GetAsync(Arg.Any<CancellationToken>()).Returns(new DeploymentModuleSnapshot(1, initialized: true,
            new Dictionary<string, bool> { [DeploymentModuleIds.Orders] = true, [DeploymentModuleIds.Collection] = false }));

        var error = await Should.ThrowAsync<BusinessException>(() => service.StartPayAsync(orderId, paymentMethod));
        error.Code.ShouldBe(DeploymentModuleErrorCodes.Disabled);
        Stub.CreateCallCount.ShouldBe(1);
        Stub.CancelCallCount.ShouldBe(0);
        Stub.DebitCallCount.ShouldBe(0);
        (await service.GetAsync(orderId)).CollectionId.ShouldBe(original.CollectionId);

        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var db = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
        (await db.Quotes.CountAsync(q => q.OrderId == orderId)).ShouldBe(1);
        await uow.CompleteAsync();
    }

    [Fact]
    public async Task StartPay_Uses_One_Admission_Through_Quote_And_Channel_Creation()
    {
        var service = GetRequiredService<OrderAppService>();
        var orderId = await CreateBusinessOrderAsync(service);
        var states = GetRequiredService<IDeploymentModuleStateReader>();
        states.GetAsync(Arg.Any<CancellationToken>()).Returns(
            new DeploymentModuleSnapshot(1, initialized: true, new Dictionary<string, bool>
            {
                [DeploymentModuleIds.Orders] = true,
                [DeploymentModuleIds.Collection] = true,
            }),
            new DeploymentModuleSnapshot(2, initialized: true, new Dictionary<string, bool>()));
        states.ClearReceivedCalls();

        Stub.OnChannelCreate = created =>
        {
            CollectionPaymentAdmission.Covers(created.BusinessType, created.BusinessId, created.Channel, null).ShouldBeTrue();
            CollectionPaymentAdmission.Covers(created.BusinessType, Guid.NewGuid(), created.Channel, null).ShouldBeFalse();
            return Task.CompletedTask;
        };

        var result = await service.StartPayAsync(orderId, "WechatNative");
        result.Outcome.ShouldBe(StartPayOutcome.ChannelCreated.ToString());
        await states.Received(1).GetAsync(Arg.Any<CancellationToken>());
        CollectionPaymentAdmission.Covers(OrderingConsts.OrderBusinessType, orderId, CollectionChannel.WechatNative, null)
            .ShouldBeFalse();
        (await Should.ThrowAsync<BusinessException>(() => service.StartPayAsync(orderId, "AlipayPrecreate")))
            .Code.ShouldBe(DeploymentModuleErrorCodes.Disabled);
    }

    [Fact]
    public async Task StartPayAsync_Quote_Survives_Channel_Failure()
    {
        var service = GetRequiredService<OrderAppService>();
        var orderId = await CreateBusinessOrderAsync(service);

        Stub.CreateException = new BusinessException(CollectionErrorCodes.ChannelNotConfigured);
        await Should.ThrowAsync<BusinessException>(
            () => service.StartPayAsync(orderId, "WechatNative"));

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            var quotes = await dbContext.Quotes.AsNoTracking()
                .Where(q => q.OrderId == orderId && q.Status == QuoteStatus.Active)
                .ToListAsync();
            var orderRow = await dbContext.Orders.AsNoTracking().SingleAsync(o => o.Id == orderId);
            await uow.CompleteAsync();

            quotes.Count.ShouldBe(1, "渠道失败后报价被回滚——StartPayAsync 的非事务边界失效");
            orderRow.Status.ShouldBe(OrderStatus.PendingPayment);
        }
    }

    [Fact]
    public async Task StartPayAsync_Refreshes_Stripe_Quote_Below_30_Minutes()
    {
        var service = GetRequiredService<OrderAppService>();
        var orderId = await CreateBusinessOrderAsync(service);

        await service.GetQuoteAsync(orderId, "StripeCheckout");
        await ShiftStripeQuoteExpiryAsync(orderId, minutesFromNow: 20);

        var result = await service.StartPayAsync(orderId, "StripeCheckout");

        result.Outcome.ShouldBe(StartPayOutcome.ChannelCreated.ToString());
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            var quotes = await dbContext.Quotes.AsNoTracking()
                .Where(q => q.OrderId == orderId && q.PayMethod == OrderingPayChannel.StripeCheckout)
                .OrderBy(q => q.CreationTime)
                .ToListAsync();
            await uow.CompleteAsync();

            quotes.Count.ShouldBe(2);
            quotes[0].Status.ShouldBe(QuoteStatus.Expired);
            quotes[1].Status.ShouldBe(QuoteStatus.Active);
            var clock = GetRequiredService<Volo.Abp.Timing.IClock>();
            (quotes[1].ExpiresAt - clock.Now).ShouldBeGreaterThanOrEqualTo(
                QuoteManager.StripeMinimumValidity.Subtract(TimeSpan.FromMinutes(1)));
        }
    }

    [Fact]
    public async Task CreateAsync_Rejects_Control_Characters_In_Subject()
    {
        var service = GetRequiredService<OrderAppService>();

        await Should.ThrowAsync<BusinessException>(() => service.CreateAsync(new Services.Dtos.CreateOrderInput
        {
            Subject = "ab\u0000cd",
            Amount = "10.00",
        }));
    }


    [Fact]
    public async Task StartPayAsync_Balance_Pays_Through_App_Service()
    {
        var service = GetRequiredService<OrderAppService>();
        var orderId = await CreateBusinessOrderAsync(service);

        var result = await service.StartPayAsync(orderId, "BalanceUsdt");

        result.Outcome.ShouldBe(StartPayOutcome.BalancePaid.ToString());
        Stub.DebitCallCount.ShouldBe(1);
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            var order = await dbContext.Orders.AsNoTracking().SingleAsync(o => o.Id == orderId);
            await uow.CompleteAsync();
            order.Status.ShouldBe(OrderStatus.Paid);
            order.PayChannel.ShouldBe(OrderingPayChannel.BalanceUsdt);
            order.BalanceTxnId.ShouldNotBeNull();
        }
    }


    [Fact]
    public async Task GetListAsync_Pages_Properly_And_Clamps_Page_Size()
    {
        var service = GetRequiredService<OrderAppService>();
        for (var i = 0; i < 3; i++)
        {
            await service.CreateAsync(new Services.Dtos.CreateOrderInput { Subject = $"pg-{i}", Amount = "1.00" });
        }

        var page1 = await service.GetListAsync(new Services.Dtos.OrderListFilterDto { SkipCount = 0, MaxResultCount = 2 });
        page1.TotalCount.ShouldBe(3);
        page1.Items.Count.ShouldBe(2);

        var page2 = await service.GetListAsync(new Services.Dtos.OrderListFilterDto { SkipCount = 2, MaxResultCount = 2 });
        page2.Items.Count.ShouldBe(1);

        var clamped = await service.GetListAsync(new Services.Dtos.OrderListFilterDto { MaxResultCount = 9999 });
        clamped.Items.Count.ShouldBe(3);
        var negativeSkip = await service.GetListAsync(new Services.Dtos.OrderListFilterDto { SkipCount = -5, MaxResultCount = 2 });
        negativeSkip.Items.Count.ShouldBe(2);
    }

    private async Task<Guid> CreateBusinessOrderAsync(OrderAppService service)
    {
        var created = await service.CreateAsync(new Services.Dtos.CreateOrderInput
        {
            Subject = "app-service-regression",
            Amount = "10.00",
        });
        return created.Id;
    }

    private async Task ShiftStripeQuoteExpiryAsync(Guid orderId, int minutesFromNow)
    {
        var now = GetRequiredService<Volo.Abp.Timing.IClock>().Now;
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
        var rows = await dbContext.Quotes
            .Where(q => q.OrderId == orderId && q.PayMethod == OrderingPayChannel.StripeCheckout)
            .ExecuteUpdateAsync(s => s.SetProperty(
                q => q.ExpiresAt,
                now.AddMinutes(minutesFromNow)));
        await uow.CompleteAsync();
        rows.ShouldBe(1);
    }
}
