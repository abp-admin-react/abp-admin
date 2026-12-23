using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Ordering.Data;
using AbpAdmin.Ordering.Entities;
using AbpAdmin.Ordering.Quotes;
using AbpAdmin.Ordering.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Ordering;

public class QuoteManagerTests : OrderingTestBase
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task Wechat_XMin_Compares_Against_Amount_Times_Rate()
    {
        await SetGlobalAsync(OrderingSettings.Quote.WechatSettlementFloor, "0.3");
        await SetGlobalAsync(OrderingSettings.Quote.WechatPercentRate, "0.006");

        var order = await CreateOrderAsync(10m);
        var quote = await QuoteForAsync(order, OrderingPayChannel.WechatNative);

        quote.PayCurrency.ShouldBe(AbpAdmin.Collection.Contracts.CollectionCurrency.Cny);
        quote.PayAmount.ShouldBe(72.44m);
    }

    [Fact]
    public async Task Wechat_XMin_Rejects_When_Cny_Comparable_Below_Min()
    {
        await SetGlobalAsync(OrderingSettings.Quote.WechatSettlementFloor, "0.5");
        await SetGlobalAsync(OrderingSettings.Quote.WechatPercentRate, "0.006");

        var order = await CreateOrderAsync(10m);
        (await Should.ThrowAsync<BusinessException>(
                () => QuoteForAsync(order, OrderingPayChannel.WechatNative)))
            .Code.ShouldBe(OrderingErrorCodes.BelowMinimumAmount);
    }

    [Fact]
    public async Task Stripe_Quote_Clamped_To_At_Least_30_Minutes()
    {
        await SetGlobalAsync(OrderingSettings.Quote.ValidityMinutes, "5");

        var order = await CreateOrderAsync(10m);
        var quote = await QuoteForAsync(order, OrderingPayChannel.StripeCheckout);

        (quote.ExpiresAt - quote.CreationTime).ShouldBeGreaterThanOrEqualTo(
            QuoteManager.StripeMinimumValidity.Subtract(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Quote_Validity_Floored_At_15_Minutes()
    {
        await SetGlobalAsync(OrderingSettings.Quote.ValidityMinutes, "5");

        var order = await CreateOrderAsync(10m);
        var quote = await QuoteForAsync(order, OrderingPayChannel.WechatNative);

        (quote.ExpiresAt - quote.CreationTime).ShouldBeGreaterThanOrEqualTo(
            TimeSpan.FromMinutes(OrderingSettings.Defaults.ValidityMinutes).Subtract(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Expired_Active_Quote_Is_Flipped_And_Requoted_Immediately()
    {
        var order = await CreateOrderAsync(10m);
        var first = await QuoteForAsync(order, OrderingPayChannel.WechatNative);

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            (await dbContext.Quotes.Where(q => q.Id == first.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(q => q.ExpiresAt, DateTime.UtcNow.AddMinutes(-1))))
                .ShouldBe(1);
            await uow.CompleteAsync();
        }

        var second = await QuoteForAsync(order, OrderingPayChannel.WechatNative);

        second.Id.ShouldNotBe(first.Id);
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            var oldRow = await dbContext.Quotes.AsNoTracking().SingleAsync(q => q.Id == first.Id);
            await uow.CompleteAsync();
            oldRow.Status.ShouldBe(QuoteStatus.Expired);
        }
    }

    [Fact]
    public async Task Concurrent_StartPay_Unique_Violation_Reads_Back_Winner_Idempotently()
    {
        var order = await CreateOrderAsync(10m);
        var method = OrderingPayChannel.WechatNative;

        var scopeFactory = GetRequiredService<IServiceScopeFactory>();
        OrdQuote winner;
        OrdQuote loser;
        using (var scope1 = scopeFactory.CreateScope())
        {
            using var uow1 = scope1.ServiceProvider.GetRequiredService<IUnitOfWorkManager>()
                .Begin(new Volo.Abp.Uow.AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true);
            var db1 = await scope1.ServiceProvider.GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            winner = new OrdQuote(Guid.NewGuid())
            {
                OrderId = order.Id,
                PayMethod = method,
                PayCurrency = AbpAdmin.Collection.Contracts.CollectionCurrency.Cny,
                PayAmount = 72.44m,
                UsdCnyRate = 7.2m,
                Status = QuoteStatus.Active,
                ExpiresAt = DateTime.UtcNow.AddMinutes(15),
                CreationTime = DateTime.UtcNow,
            };
            await db1.Quotes.AddAsync(winner);
            await db1.SaveChangesAsync();

            Task<OrdQuote> loserTask;
            using (var scope2 = scopeFactory.CreateScope())
            {
                loserTask = Task.Run(async () =>
                {
                    using var uow2 = scope2.ServiceProvider.GetRequiredService<IUnitOfWorkManager>()
                        .Begin(new Volo.Abp.Uow.AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true);
                    var quote = await scope2.ServiceProvider.GetRequiredService<QuoteManager>()
                        .GetOrCreateActiveQuoteAsync(order, method);
                    await uow2.CompleteAsync();
                    return quote;
                });

                await Task.Delay(500);
                await uow1.CompleteAsync();
                loser = await loserTask;
            }
            loser.Id.ShouldBe(winner.Id);
        }

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
            var active = await dbContext.Quotes.AsNoTracking()
                .Where(q => q.OrderId == order.Id && q.PayMethod == method && q.Status == QuoteStatus.Active)
                .ToListAsync();
            await uow.CompleteAsync();
            active.Count.ShouldBe(1);
            active[0].Id.ShouldBe(winner.Id);
        }
    }

    private async Task<OrdQuote> QuoteForAsync(OrdOrder order, OrderingPayChannel method)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var quote = await GetRequiredService<QuoteManager>().GetOrCreateActiveQuoteAsync(order, method);
        await uow.CompleteAsync();
        return quote;
    }

    private async Task<OrdOrder> CreateOrderAsync(decimal amount)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetRequiredService<IDbContextProvider<OrderingDbContext>>().GetDbContextAsync();
        var order = new OrdOrder(Guid.NewGuid())
        {
            OrderNo = "ORD-QUOTE-" + Guid.NewGuid().ToString("N")[..8],
            UserId = UserId,
            OrderType = OrderType.Business,
            Subject = "quote-test",
            Amount = amount,
            Currency = "USD",
            Status = OrderStatus.PendingPayment,
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            CreationTime = DateTime.UtcNow,
        };
        await dbContext.Orders.AddAsync(order);
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
        return order;
    }

    private Task SetGlobalAsync(string name, string value)
    {
        return GetRequiredService<ISettingManager>().SetGlobalAsync(name, value);
    }
}
