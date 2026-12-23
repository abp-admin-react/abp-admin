using Npgsql;
using System;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Modules;
using AbpAdmin.Ordering.Data;
using AbpAdmin.Ordering.Entities;
using AbpAdmin.Ordering.Settings;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.Domain.Services;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Settings;
using Volo.Abp.Timing;

namespace AbpAdmin.Ordering.Quotes;

public record ChannelQuoteConfig(
    decimal SettlementFloor,
    decimal FixedFee,
    decimal FixedFeeRate,
    decimal PercentRate,
    decimal UsdCnyRate);

public class QuoteManager : DomainService
{
    public static readonly TimeSpan StripeMinimumValidity = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan StripeMaximumValidity = TimeSpan.FromHours(24);

    private readonly IDbContextProvider<OrderingDbContext> _dbContextProvider;
    private readonly ISettingProvider _settingProvider;
    private readonly IClock _clock;
    private readonly IDeploymentModuleStateReader _moduleStates;

    public QuoteManager(
        IDbContextProvider<OrderingDbContext> dbContextProvider,
        ISettingProvider settingProvider,
        IClock clock,
        IDeploymentModuleStateReader moduleStates)
    {
        _dbContextProvider = dbContextProvider;
        _settingProvider = settingProvider;
        _clock = clock;
        _moduleStates = moduleStates;
    }

    public virtual async Task<OrdQuote> GetOrCreateActiveQuoteAsync(OrdOrder order, OrderingPayChannel method)
    {
        if (order.OrderType != OrderType.Business)
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderStatus)
                .WithData("OrderId", order.Id);
        }

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var now = _clock.Now;

        var active = await dbContext.Quotes.FirstOrDefaultAsync(q =>
            q.OrderId == order.Id && q.PayMethod == method && q.Status == QuoteStatus.Active);

        if (active != null && active.ExpiresAt > now)
        {
            return active;
        }

        await CheckNewQuoteAsync(order, method);
        if (active != null)
        {
            active.Status = QuoteStatus.Expired;
            await dbContext.SaveChangesAsync();
        }

        return await InsertNewQuoteAsync(order, method, now);
    }

    /// <summary>Stripe 会拒绝有效期不足 30 分钟的报价。普通查询仍会返回这笔未过期报价，必须主动刷新才能继续支付。</summary>
    public virtual async Task<OrdQuote> RefreshAsync(OrdOrder order, OrderingPayChannel method)
    {
        if (order.OrderType != OrderType.Business)
        {
            throw new BusinessException(OrderingErrorCodes.InvalidOrderStatus)
                .WithData("OrderId", order.Id);
        }

        await CheckNewQuoteAsync(order, method);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var now = _clock.Now;

        var active = await dbContext.Quotes.FirstOrDefaultAsync(q =>
            q.OrderId == order.Id && q.PayMethod == method && q.Status == QuoteStatus.Active);
        if (active != null)
        {
            active.Status = QuoteStatus.Expired;
            await dbContext.SaveChangesAsync();
        }

        return await InsertNewQuoteAsync(order, method, now);
    }

    private async Task CheckNewQuoteAsync(OrdOrder order, OrderingPayChannel method)
    {
        if (!CollectionPaymentAdmission.Covers(OrderingConsts.OrderBusinessType, order.Id,
                method.ToCollectionChannel(), method.BalanceCurrency())
            && !(await _moduleStates.GetAsync()).IsEnabled(DeploymentModuleIds.Orders))
        {
            throw new BusinessException(DeploymentModuleErrorCodes.Disabled)
                .WithData("ModuleId", DeploymentModuleIds.Orders);
        }
    }

    private async Task<OrdQuote> InsertNewQuoteAsync(OrdOrder order, OrderingPayChannel method, DateTime now)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var (config, currency, basis) = await ResolveMethodBasisAsync(order, method);
        AssertNotBelowMinimum(order, method, config);

        var expiresAt = now + await GetValidityAsync();
        if (method == OrderingPayChannel.StripeCheckout)
        {
            var min = now.Add(StripeMinimumValidity);
            var max = now.Add(StripeMaximumValidity);
            expiresAt = expiresAt < min ? min : (expiresAt > max ? max : expiresAt);
        }

        var quote = new OrdQuote(GuidGenerator.Create())
        {
            OrderId = order.Id,
            PayMethod = method,
            PayCurrency = currency,
            PayAmount = QuoteFeeMath.ComputePayAmount(basis, config.PercentRate, config.FixedFee),
            UsdCnyRate = config.UsdCnyRate,
            Status = QuoteStatus.Active,
            ExpiresAt = expiresAt,
            CreationTime = now,
        };

        await dbContext.Quotes.AddAsync(quote);
        try
        {
            await dbContext.SaveChangesAsync();
            return quote;
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException pg && pg.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            dbContext.Entry(quote).State = EntityState.Detached;
            var winner = await dbContext.Quotes.AsNoTracking().FirstAsync(q =>
                q.OrderId == order.Id && q.PayMethod == method && q.Status == QuoteStatus.Active);
            return winner;
        }
    }

    private async Task<(ChannelQuoteConfig Config, AbpAdmin.Collection.Contracts.CollectionCurrency Currency, decimal Basis)> ResolveMethodBasisAsync(
        OrdOrder order, OrderingPayChannel method)
    {
        var usdCny = await GetDecimalAsync(OrderingSettings.Quote.UsdCnyRate, OrderingSettings.Defaults.UsdCnyRateValue);
        var amount = order.Amount ?? throw new BusinessException(OrderingErrorCodes.InvalidOrderStatus)
            .WithData("OrderId", order.Id);

        return method switch
        {
            OrderingPayChannel.WechatNative => (await GetConfigAsync(
                OrderingSettings.Quote.WechatSettlementFloor, OrderingSettings.Quote.WechatFixedFee,
                OrderingSettings.Quote.WechatFixedFeeRate, OrderingSettings.Quote.WechatPercentRate, usdCny),
                AbpAdmin.Collection.Contracts.CollectionCurrency.Cny, amount * usdCny),
            OrderingPayChannel.AlipayPrecreate => (await GetConfigAsync(
                OrderingSettings.Quote.AlipaySettlementFloor, OrderingSettings.Quote.AlipayFixedFee,
                OrderingSettings.Quote.AlipayFixedFeeRate, OrderingSettings.Quote.AlipayPercentRate, usdCny),
                AbpAdmin.Collection.Contracts.CollectionCurrency.Cny, amount * usdCny),
            OrderingPayChannel.StripeCheckout => (await GetConfigAsync(
                OrderingSettings.Quote.StripeSettlementFloor, OrderingSettings.Quote.StripeFixedFee,
                OrderingSettings.Quote.StripeFixedFeeRate, OrderingSettings.Quote.StripePercentRate, usdCny),
                AbpAdmin.Collection.Contracts.CollectionCurrency.Usd, amount),
            OrderingPayChannel.BalanceUsdt => (await GetConfigAsync(
                OrderingSettings.Quote.BalanceUsdtSettlementFloor, OrderingSettings.Quote.BalanceUsdtFixedFee,
                OrderingSettings.Quote.BalanceUsdtFixedFeeRate, OrderingSettings.Quote.BalanceUsdtPercentRate, usdCny),
                AbpAdmin.Collection.Contracts.CollectionCurrency.Usdt, amount),
            OrderingPayChannel.BalanceUsdc => (await GetConfigAsync(
                OrderingSettings.Quote.BalanceUsdcSettlementFloor, OrderingSettings.Quote.BalanceUsdcFixedFee,
                OrderingSettings.Quote.BalanceUsdcFixedFeeRate, OrderingSettings.Quote.BalanceUsdcPercentRate, usdCny),
                AbpAdmin.Collection.Contracts.CollectionCurrency.Usdc, amount),
            _ => throw new ArgumentOutOfRangeException(nameof(method), method, null),
        };
    }

    private static void AssertNotBelowMinimum(OrdOrder order, OrderingPayChannel method, ChannelQuoteConfig config)
    {
        if (!QuoteFeeMath.TryComputeXMin(
                config.SettlementFloor, config.FixedFee, config.FixedFeeRate, config.PercentRate,
                out var xMin, out var error))
        {
            throw new BusinessException(OrderingErrorCodes.InvalidQuoteConfig).WithData("Error", error ?? "invalid fee config");
        }

        if (xMin == null)
        {
            return;
        }

        var comparable = method is OrderingPayChannel.WechatNative or OrderingPayChannel.AlipayPrecreate
            ? order.Amount!.Value * config.UsdCnyRate
            : order.Amount!.Value;

        if (comparable < xMin.Value)
        {
            throw new BusinessException(OrderingErrorCodes.BelowMinimumAmount)
                .WithData("Minimum", xMin.Value)
                .WithData("Method", method);
        }
    }

    private async Task<ChannelQuoteConfig> GetConfigAsync(
        string settlementFloorKey, string fixedFeeKey, string fixedFeeRateKey, string percentRateKey, decimal usdCny)
    {
        return new ChannelQuoteConfig(
            await GetDecimalAsync(settlementFloorKey, 0m),
            await GetDecimalAsync(fixedFeeKey, 0m),
            await GetDecimalAsync(fixedFeeRateKey, 0m),
            await GetDecimalAsync(percentRateKey, OrderingSettings.Defaults.DefaultPercentRateValue),
            usdCny);
    }

    private async Task<TimeSpan> GetValidityAsync()
    {
        var minutes = (int)await GetDecimalAsync(
            OrderingSettings.Quote.ValidityMinutes, OrderingSettings.Defaults.ValidityMinutes);
        if (minutes < OrderingSettings.Defaults.ValidityMinutes)
        {
            minutes = OrderingSettings.Defaults.ValidityMinutes;
        }

        return TimeSpan.FromMinutes(minutes);
    }

    private async Task<decimal> GetDecimalAsync(string key, decimal fallback)
    {
        var raw = await _settingProvider.GetOrNullAsync(key);
        return AbpAdmin.Collection.Contracts.CollectionAmounts.TryParse(raw, out var value) ? value : fallback;
    }
}
