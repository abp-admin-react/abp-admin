using AbpAdmin.Collection.Ledger;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Balances;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Collection.Settings;
using AbpAdmin.Modules;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.Domain.Services;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Settings;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace AbpAdmin.Collection.Withdrawals;

public class WithdrawManager : DomainService
{
    public const string BlackHoleAddress = "0x0000000000000000000000000000000000000000";

    private readonly CollectionBalanceManager _balances;
    private readonly CollectionLedgerPoster _ledger;
    private readonly IDbContextProvider<CollectionDbContext> _dbContextProvider;
    private readonly ISettingProvider _settings;
    private readonly IClock _clock;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IDeploymentModuleStateReader _moduleStates;

    public WithdrawManager(
        CollectionBalanceManager balances,
        CollectionLedgerPoster ledger,
        IDbContextProvider<CollectionDbContext> dbContextProvider,
        ISettingProvider settings,
        IClock clock,
        IUnitOfWorkManager unitOfWorkManager,
        IDeploymentModuleStateReader moduleStates)
    {
        _balances = balances;
        _ledger = ledger;
        _dbContextProvider = dbContextProvider;
        _settings = settings;
        _clock = clock;
        _unitOfWorkManager = unitOfWorkManager;
        _moduleStates = moduleStates;
    }

    /// <summary>冻结总额、检查当日笔数、保存订单和过账必须在同一事务中完成。额度不足或落单失败时须回滚冻结。</summary>
    public virtual async Task<ColWithdrawOrder> SubmitAsync(
        Guid userId, CollectionCurrency currency, string toAddress, decimal amount)
    {
        if (!(await _moduleStates.GetAsync()).IsEnabled(DeploymentModuleIds.Chain))
        {
            throw new BusinessException(DeploymentModuleErrorCodes.Disabled)
                .WithData("ModuleId", DeploymentModuleIds.Chain);
        }

        await AssertEnabledAsync();
        await AssertNotHaltedAsync();
        if (currency != CollectionCurrency.Usdt && currency != CollectionCurrency.Usdc)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount).WithData("Currency", currency);
        }

        toAddress = ValidateAddress(toAddress);

        amount = Truncate8(amount);
        if (amount <= 0)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount).WithData("Amount", amount);
        }

        var minAmount = await _settings.GetDecimalAsync(CollectionSettings.Withdraw.MinAmount, WithdrawDefaults.MinAmount);
        if (amount < minAmount)
        {
            throw new BusinessException(CollectionErrorCodes.WithdrawBelowMin)
                .WithData("Amount", CollectionAmounts.Format(amount))
                .WithData("Min", CollectionAmounts.Format(minAmount));
        }

        var maxAmount = await GetPerOrderAmountLimitAsync();
        if (maxAmount > 0 && amount > maxAmount)
        {
            throw new BusinessException(CollectionErrorCodes.WithdrawDailyAmountExceeded)
                .WithData("Amount", CollectionAmounts.Format(amount))
                .WithData("Max", CollectionAmounts.Format(maxAmount));
        }

        var feeRate = await _settings.GetDecimalAsync(CollectionSettings.Withdraw.FeeRate, WithdrawDefaults.FeeRate);
        var fee = Truncate8(amount * feeRate);
        var actual = amount - fee;
        if (actual <= 0)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount)
                .WithData("Reason", "fee covers the whole amount");
        }

        AssertAmbientTransactionIfAny();
        if (_unitOfWorkManager.Current != null)
        {
            return await SubmitCoreAsync(userId, currency, toAddress, amount, fee, actual, feeRate);
        }

        using var uow = _unitOfWorkManager.Begin(isTransactional: true);
        var order = await SubmitCoreAsync(userId, currency, toAddress, amount, fee, actual, feeRate);
        await uow.CompleteAsync();
        return order;
    }

    private async Task<ColWithdrawOrder> SubmitCoreAsync(
        Guid userId, CollectionCurrency currency, string toAddress,
        decimal amount, decimal fee, decimal actual, decimal feeRate)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var orderId = GuidGenerator.Create();
        var now = _clock.Now;

        foreach (var lockCurrency in new[] { CollectionCurrency.Usdt, CollectionCurrency.Usdc })
        {
            await dbContext.Balances
                .Where(b => b.UserId == userId && b.Currency == lockCurrency)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Version, b => b.Version + 1));
        }

        await _balances.FreezeAsync(userId, currency, amount, orderId);

        var utcToday = now.Date;
        var todayCount = await dbContext.WithdrawOrders.AsNoTracking()
            .Where(o => o.UserId == userId && o.CreationTime >= utcToday
                        && o.Status != WithdrawStatus.Cancelled && o.Status != WithdrawStatus.Rejected)
            .CountAsync();

        var maxCount = await GetSettingIntAsync(CollectionSettings.Withdraw.MaxDailyCount, WithdrawDefaults.MaxDailyCount);
        if (todayCount >= maxCount)
        {
            throw new BusinessException(CollectionErrorCodes.WithdrawDailyCountExceeded)
                .WithData("Count", todayCount).WithData("Max", maxCount);
        }

        var order = new ColWithdrawOrder(orderId)
        {
            UserId = userId,
            Currency = currency,
            NetworkName = AbpAdmin.Collection.Contracts.CollectionNetworkConsts.BscNetworkName,
            ToAddress = toAddress,
            Amount = amount,
            Fee = fee,
            ActualAmount = actual,
            FeeRate = feeRate,
            Status = WithdrawStatus.Pending,
            StatusChangedAt = now,
            CreationTime = now,
        };
        dbContext.WithdrawOrders.Add(order);
        await dbContext.SaveChangesAsync();

        await _ledger.PostFreezeAsync(order);
        return order;
    }

    private async Task<decimal> GetPerOrderAmountLimitAsync()
    {
        var raw = await _settings.GetOrNullAsync(CollectionSettings.Withdraw.MaxDailyAmount);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return 0m;
        }

        if (!decimal.TryParse(raw, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var v) || v < 0)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount)
                .WithData("Reason", $"MaxDailyAmount 配置非法：{raw}");
        }

        return v;
    }


    public virtual async Task CancelAsync(Guid userId, Guid orderId)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var order = await FindOwnedAsync(userId, orderId);
        await CasTransitionAsync(order.Id, WithdrawStatus.Pending, WithdrawStatus.Cancelled,
            auditUserId: null, auditRemark: null, auditTime: null, failReason: "用户撤单");
        await _balances.UnfreezeAsync(order.UserId, order.Currency, order.Amount, order.Id);
        await _ledger.PostUnfreezeAsync(order);
        await uow.CompleteAsync();
    }


    public virtual async Task ApproveAsync(Guid orderId, Guid? auditUserId, string? remark)
    {
        await AssertNotHaltedAsync();

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var order = await FindAsync(orderId);
        var now = _clock.Now;
        await CasTransitionAsync(order.Id, WithdrawStatus.Pending, WithdrawStatus.Processing,
            auditUserId, remark, now, failReason: null);
        await _balances.DeductFrozenAsync(order.UserId, order.Currency, order.Amount, order.Id);
        await _ledger.PostApproveAsync(order);
        await _ledger.PostFeeTakeAsync(order);
        await uow.CompleteAsync();
    }


    public virtual async Task RejectAsync(Guid orderId, Guid auditUserId, string remark)
    {
        if (string.IsNullOrWhiteSpace(remark))
        {
            throw new BusinessException(CollectionErrorCodes.WithdrawRemarkRequired);
        }

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var order = await FindAsync(orderId);
        var now = _clock.Now;
        await CasTransitionAsync(order.Id, WithdrawStatus.Pending, WithdrawStatus.Rejected,
            auditUserId, remark, now, remark);
        await _balances.UnfreezeAsync(order.UserId, order.Currency, order.Amount, order.Id);
        await _ledger.PostUnfreezeAsync(order);
        await uow.CompleteAsync();
    }


    public virtual async Task RefundAfterApproveAsync(ColWithdrawOrder verifiedAttempt, Guid? auditUserId, string remark)
    {
        if (string.IsNullOrWhiteSpace(remark))
        {
            throw new BusinessException(CollectionErrorCodes.WithdrawRemarkRequired);
        }

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var order = await FindAsync(verifiedAttempt.Id);
        var now = _clock.Now;
        await CasTransitionAsync(order.Id, WithdrawStatus.BroadcastFailed, WithdrawStatus.Rejected,
            auditUserId, remark, now, remark, verifiedAttempt);
        await _balances.RefundAsync(order.UserId, order.Currency, order.Amount, order.Id);
        await _ledger.PostRefundAsync(order);
        await _ledger.PostFeeRefundAsync(order);
        await uow.CompleteAsync();
    }

    public virtual async Task<ColWithdrawOrder> FindAsync(Guid orderId)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var order = await dbContext.WithdrawOrders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orderId);
        return order ?? throw new BusinessException(CollectionErrorCodes.WithdrawNotFound)
            .WithData("WithdrawOrderId", orderId);
    }

    public virtual async Task<bool> IsEnabledAsync()
    {
        return await _settings.IsTrueAsync(CollectionSettings.Withdraw.Enabled);
    }

    private async Task AssertEnabledAsync()
    {
        if (!await IsEnabledAsync())
        {
            throw new BusinessException(CollectionErrorCodes.WithdrawDisabled);
        }
    }

    private async Task AssertNotHaltedAsync()
    {
        var halt = await _settings.IsTrueAsync(CollectionSettings.Withdraw.Halt);
        if (halt)
        {
            throw new BusinessException(CollectionErrorCodes.WithdrawHalted);
        }
    }

    private async Task<ColWithdrawOrder> FindOwnedAsync(Guid userId, Guid orderId)
    {
        var order = await FindAsync(orderId);
        if (order.UserId != userId)
        {
            throw new BusinessException(CollectionErrorCodes.WithdrawNotOwner)
                .WithData("WithdrawOrderId", orderId);
        }

        return order;
    }

    private async Task CasTransitionAsync(
        Guid orderId, WithdrawStatus from, WithdrawStatus to,
        Guid? auditUserId, string? auditRemark, DateTime? auditTime, string? failReason,
        ColWithdrawOrder? verifiedAttempt = null)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var now = _clock.Now;
        var query = dbContext.WithdrawOrders.Where(o => o.Id == orderId && o.Status == from);
        if (verifiedAttempt != null)
        {
            query = MatchBroadcastAttempt(query, verifiedAttempt);
        }
        var rows = await query
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, to)
                .SetProperty(o => o.StatusChangedAt, now)
                .SetProperty(o => o.AuditUserId, auditUserId)
                .SetProperty(o => o.AuditRemark, auditRemark)
                .SetProperty(o => o.AuditTime, auditTime)
                .SetProperty(o => o.FailReason, failReason));
        if (rows == 0)
        {
            throw new BusinessException(CollectionErrorCodes.WithdrawInvalidStatus)
                .WithData("WithdrawOrderId", orderId)
                .WithData("From", from.ToString())
                .WithData("To", to.ToString());
        }
    }

    internal static IQueryable<ColWithdrawOrder> MatchBroadcastAttempt(
        IQueryable<ColWithdrawOrder> orders, ColWithdrawOrder attempt)
    {
        return orders.Where(order => order.Id == attempt.Id && order.NetworkName == attempt.NetworkName
                                     && order.TxHash == attempt.TxHash
                                     && order.NonceUsed == attempt.NonceUsed
                                     && order.BroadcastSenderAddress == attempt.BroadcastSenderAddress
                                     && order.RetryCount == attempt.RetryCount);
    }

    internal static string RequireBroadcastSender(ColWithdrawOrder order)
    {
        if (!HasBroadcastSender(order))
        {
            throw new BusinessException(CollectionErrorCodes.WithdrawBroadcastSenderUnknown)
                .WithData("Reason", "缺少原广播发送地址或 nonce，请先核实链上交易");
        }

        return order.BroadcastSenderAddress!;
    }

    internal static bool HasBroadcastSender(ColWithdrawOrder order) =>
        order.NonceUsed is >= 0 && order.BroadcastSenderAddress is { } sender
        && System.Text.RegularExpressions.Regex.IsMatch(sender, "^0x[0-9a-f]{40}$");

    internal async Task<bool> HasOtherCompletedAttemptAsync(ColWithdrawOrder order, CancellationToken ct = default)
    {
        var sender = RequireBroadcastSender(order);
        var db = await _dbContextProvider.GetDbContextAsync();
        return await db.WithdrawOrders.AsNoTracking().AnyAsync(other => other.Id != order.Id
            && other.NetworkName == order.NetworkName && other.BroadcastSenderAddress == sender
            && other.NonceUsed == order.NonceUsed && other.Status == WithdrawStatus.Completed
            && other.TxHash != null && other.TxHash != "", ct);
    }

    private static string ValidateAddress(string toAddress)
    {
        toAddress = (toAddress ?? string.Empty).Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(toAddress, "^0x[0-9a-fA-F]{40}$")
            || toAddress.Equals(BlackHoleAddress, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException(CollectionErrorCodes.WithdrawInvalidAddress)
                .WithData("ToAddress", toAddress);
        }

        return toAddress.ToLowerInvariant();
    }

    private static decimal Truncate8(decimal value)
    {
        return decimal.Truncate(value * 100_000_000m) / 100_000_000m;
    }

    private async Task<int> GetSettingIntAsync(string key, int fallback)
    {
        var raw = await _settings.GetOrNullAsync(key);
        return int.TryParse(raw, out var v) && v >= 0 ? v : fallback;
    }

    private void AssertAmbientTransactionIfAny()
    {
        var current = _unitOfWorkManager.Current;
        if (current != null && !current.Options.IsTransactional)
        {
            throw new InvalidOperationException(
                "WithdrawManager must run inside a transactional unit of work (or none, so one can be self-opened).");
        }
    }
}
