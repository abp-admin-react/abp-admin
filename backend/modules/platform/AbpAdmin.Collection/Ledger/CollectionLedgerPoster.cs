using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Ledger.Integration.Contracts;
using Volo.Abp.Domain.Services;

namespace AbpAdmin.Collection.Ledger;

public class CollectionLedgerPoster : DomainService
{
    private readonly ILedgerIntegrationService _ledger;

    public CollectionLedgerPoster(ILedgerIntegrationService ledger)
    {
        _ledger = ledger;
    }

    public virtual Task<Guid> PostBalanceAdjustmentAsync(Guid adjustmentId, Guid userId,
        Contracts.CollectionCurrency currency, decimal signedAmount, string reason, Guid reviewerId)
    {
        return _ledger.PostAsync(new FinanceBizEvent(
            FinanceBizTypes.WalletAdjustment, adjustmentId.ToString("D"), signedAmount > 0m ? "increase" : "decrease",
            CurrencyCode(currency), Math.Abs(signedAmount), UserId: userId,
            Summary: reason, OperatorId: reviewerId));
    }

    public static string CurrencyCode(Contracts.CollectionCurrency currency)
    {
        return currency switch
        {
            Contracts.CollectionCurrency.Usdt => "USDT",
            Contracts.CollectionCurrency.Usdc => "USDC",
            _ => throw new Volo.Abp.BusinessException(Contracts.CollectionErrorCodes.InvalidAmount)
                .WithData("Currency", currency),
        };
    }

    public virtual Task<Guid> PostDepositCreditAsync(Guid depositOrderId, Guid userId, Contracts.CollectionCurrency currency, decimal amount)
    {
        return _ledger.PostAsync(new FinanceBizEvent(
            FinanceBizTypes.Deposit, depositOrderId.ToString("D"), FinanceBizTypes.Phases.Pay,
            CurrencyCode(currency), amount,
            UserId: userId,
            From: Ref(FinanceAccountCodes.OnChainAsset),
            To: Ref(FinanceAccountCodes.UserAvailable, FinOwnerType.User, userId.ToString()),
            Summary: $"充值入账 {amount:0.########} {currency}"));
    }

    public virtual async Task<Guid?> PostDepositFeeAsync(Guid depositOrderId, Guid userId, Contracts.CollectionCurrency currency, decimal fee)
    {
        if (fee == 0m)
        {
            return null;
        }

        return await _ledger.PostAsync(new FinanceBizEvent(
            FinanceBizTypes.Deposit, depositOrderId.ToString("D"), FinanceBizTypes.Phases.Fee,
            CurrencyCode(currency), fee,
            UserId: userId,
            From: Ref(FinanceAccountCodes.UserAvailable, FinOwnerType.User, userId.ToString()),
            To: Ref(FinanceAccountCodes.WithdrawFeeIncome),
            Summary: $"充值手续费 {fee:0.########} {CurrencyCode(currency)}"));
    }

    internal static (decimal FeeRate, decimal Fee, decimal Actual) SnapshotDepositFee(decimal feeRate, decimal? gross)
    {
        if (gross is not { } value)
        {
            return (feeRate, 0m, 0m);
        }

        var rate = Math.Clamp(feeRate, 0m, 1m);
        var fee = rate <= 0 ? 0m : decimal.Truncate(value * rate * 100_000_000m) / 100_000_000m;
        return (feeRate, fee, value - fee);
    }

    public static decimal ResolveCreditAmount(decimal? amount, decimal? actualAmount, decimal? fee)
    {
        if (actualAmount is { } actual && actual > 0m)
        {
            return actual;
        }

        if (amount is not { } gross)
        {
            return 0m;
        }

        return fee is > 0m ? gross - fee.Value : gross;
    }

    public virtual Task<Guid> PostFreezeAsync(ColWithdrawOrder order)
    {
        return _ledger.PostAsync(Event(order, FinanceBizTypes.Phases.Freeze, order.Amount,
            From: Ref(FinanceAccountCodes.UserAvailable, FinOwnerType.User, order.UserId.ToString()),
            To: Ref(FinanceAccountCodes.UserFrozen, FinOwnerType.User, order.UserId.ToString()),
            summary: $"提现冻结 {order.Amount:0.########} {order.Currency}"));
    }

    public virtual Task<Guid> PostUnfreezeAsync(ColWithdrawOrder order)
    {
        return _ledger.PostAsync(Event(order, FinanceBizTypes.Phases.Unfreeze, order.Amount,
            From: Ref(FinanceAccountCodes.UserFrozen, FinOwnerType.User, order.UserId.ToString()),
            To: Ref(FinanceAccountCodes.UserAvailable, FinOwnerType.User, order.UserId.ToString()),
            summary: "提现解冻"));
    }

    public virtual Task<Guid> PostApproveAsync(ColWithdrawOrder order)
    {
        return _ledger.PostAsync(Event(order, FinanceBizTypes.Phases.Approve, order.ActualAmount,
            From: Ref(FinanceAccountCodes.UserFrozen, FinOwnerType.User, order.UserId.ToString()),
            To: Ref(FinanceAccountCodes.AccountsPayable),
            summary: $"提现审核通过，应付 {order.ActualAmount:0.########} {order.Currency}"));
    }

    public virtual async Task<Guid?> PostFeeTakeAsync(ColWithdrawOrder order)
    {
        if (order.Fee == 0m)
        {
            return null;
        }

        return await _ledger.PostAsync(Event(order, FinanceBizTypes.Phases.FeeTake, order.Fee,
            From: Ref(FinanceAccountCodes.UserFrozen, FinOwnerType.User, order.UserId.ToString()),
            To: Ref(FinanceAccountCodes.WithdrawFeeIncome),
            summary: $"提现手续费 {order.Fee:0.########} {order.Currency}"));
    }

    public virtual Task<Guid> PostPayoutAsync(ColWithdrawOrder order, string txHash)
    {
        return _ledger.PostAsync(Event(order, FinanceBizTypes.Phases.Payout, order.ActualAmount,
            From: Ref(FinanceAccountCodes.AccountsPayable),
            To: Ref(FinanceAccountCodes.OnChainAsset),
            summary: $"提现打款完成 {txHash}"));
    }

    public virtual Task<Guid> PostRefundAsync(ColWithdrawOrder order)
    {
        return _ledger.PostAsync(Event(order, FinanceBizTypes.Phases.Refund, order.ActualAmount,
            From: Ref(FinanceAccountCodes.AccountsPayable),
            To: Ref(FinanceAccountCodes.UserAvailable, FinOwnerType.User, order.UserId.ToString()),
            summary: "提现失败退款"));
    }

    public virtual async Task<Guid?> PostFeeRefundAsync(ColWithdrawOrder order)
    {
        if (order.Fee == 0m)
        {
            return null;
        }

        return await _ledger.PostAsync(Event(order, FinanceBizTypes.Phases.FeeRefund, order.Fee,
            From: Ref(FinanceAccountCodes.WithdrawFeeIncome),
            To: Ref(FinanceAccountCodes.UserAvailable, FinOwnerType.User, order.UserId.ToString()),
            summary: "提现退手续费"));
    }

    public virtual Task<Guid> PostOpeningAsync(Guid userId, Contracts.CollectionCurrency currency, decimal amount)
    {
        var code = CurrencyCode(currency);
        return _ledger.PostAsync(new FinanceBizEvent(
            FinanceBizTypes.Wallet, $"opening:{userId:N}:{code}", FinanceBizTypes.Phases.Post,
            code, amount,
            UserId: userId,
            From: Ref(FinanceAccountCodes.OnChainAsset),
            To: Ref(FinanceAccountCodes.UserAvailable, FinOwnerType.User, userId.ToString()),
            Summary: $"存量余额开账 {amount:0.########} {currency}"));
    }

    public virtual Task<decimal> GetUserAvailableBalanceAsync(Guid userId, Contracts.CollectionCurrency currency)
    {
        return _ledger.GetBalanceAsync(
            Ref(FinanceAccountCodes.UserAvailable, FinOwnerType.User, userId.ToString()), CurrencyCode(currency));
    }

    public virtual Task<decimal> GetUserFrozenBalanceAsync(Guid userId, Contracts.CollectionCurrency currency)
    {
        return _ledger.GetBalanceAsync(
            Ref(FinanceAccountCodes.UserFrozen, FinOwnerType.User, userId.ToString()), CurrencyCode(currency));
    }

    public virtual Task<decimal> GetOrderPrepayBalanceAsync(Guid userId, Contracts.CollectionCurrency currency)
    {
        return _ledger.GetBalanceAsync(
            Ref(FinanceAccountCodes.Unearned, FinOwnerType.User, userId.ToString(), FinanceAccountCodes.OrderPrepayBucket),
            CurrencyCode(currency));
    }

    public virtual Task<Guid> PostOrderDebitAsync(Guid balanceTxnId, Guid userId, Contracts.CollectionCurrency currency, decimal amount)
    {
        var code = CurrencyCode(currency);
        return _ledger.PostAsync(new FinanceBizEvent(
            FinanceBizTypes.OrderWallet, balanceTxnId.ToString("D"), FinanceBizTypes.Phases.OrderDebit,
            code, amount,
            UserId: userId,
            From: Ref(FinanceAccountCodes.UserAvailable, FinOwnerType.User, userId.ToString()),
            To: Ref(FinanceAccountCodes.Unearned, FinOwnerType.User, userId.ToString(), FinanceAccountCodes.OrderPrepayBucket),
            Summary: "订单余额扣款"));
    }

    public virtual Task<Guid> PostOrderDebitReverseAsync(Guid balanceTxnId)
    {
        return _ledger.ReverseAsync(
            FinanceBizTypes.OrderWallet, balanceTxnId.ToString("D"), FinanceBizTypes.Phases.OrderDebit);
    }

    public virtual Task<bool> HasOrderDebitVoucherAsync(Guid balanceTxnId)
    {
        return _ledger.HasVoucherAsync(
            FinanceBizTypes.OrderWallet, balanceTxnId.ToString("D"), FinanceBizTypes.Phases.OrderDebit);
    }

    public virtual async Task<IReadOnlySet<string>> FindOrderDebitVoucherRefsAsync(IReadOnlyCollection<string> balanceTxnIds)
    {
        var found = await _ledger.FindVoucherRefsAsync(
            FinanceBizTypes.OrderWallet, FinanceBizTypes.Phases.OrderDebit, balanceTxnIds);
        return found.ToHashSet(StringComparer.Ordinal);
    }

    public virtual Task<Guid> PostOrderRefundAsync(Guid refundId, Guid userId, Contracts.CollectionCurrency currency, decimal amount)
    {
        var code = CurrencyCode(currency);
        return _ledger.PostAsync(new FinanceBizEvent(
            FinanceBizTypes.OrderWallet, refundId.ToString("D"), FinanceBizTypes.Phases.OrderRefund,
            code, amount,
            UserId: userId,
            From: Ref(FinanceAccountCodes.Unearned, FinOwnerType.User, userId.ToString(), FinanceAccountCodes.OrderPrepayBucket),
            To: Ref(FinanceAccountCodes.UserAvailable, FinOwnerType.User, userId.ToString()),
            Summary: "订单退回钱包"));
    }

    public virtual Task<System.Collections.Generic.IReadOnlyList<FinanceUserBalanceLine>> ListUserLiabilityBalancesAsync()
    {
        return _ledger.ListUserLiabilityBalancesAsync();
    }

    private static FinanceBizEvent Event(
        ColWithdrawOrder order, string phase, decimal amount,
        AccountRef? From = null, AccountRef? To = null, string? summary = null)
    {
        return new FinanceBizEvent(
            FinanceBizTypes.Withdraw, order.Id.ToString("D"), phase,
            CurrencyCode(order.Currency), amount,
            UserId: order.UserId,
            From: From,
            To: To,
            Summary: summary);
    }

    private static AccountRef Ref(string code, FinOwnerType? owner = null, string? ownerId = null, string? bucket = null)
    {
        return new AccountRef(code, owner, ownerId, bucket);
    }
}
