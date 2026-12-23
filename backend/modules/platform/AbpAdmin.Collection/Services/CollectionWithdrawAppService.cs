using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Collection.Withdrawals;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.EntityFrameworkCore;

namespace AbpAdmin.Collection.Services;

public class CreateWithdrawInput
{
    public string Currency { get; set; } = default!;

    public string ToAddress { get; set; } = default!;

    public string Amount { get; set; } = default!;
}

public class WithdrawOrderDto
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public string? UserDisplayName { get; set; }

    public string Currency { get; set; } = default!;

    public string NetworkName { get; set; } = default!;

    public string ToAddress { get; set; } = default!;

    public string Amount { get; set; } = default!;

    public string Fee { get; set; } = default!;

    public string ActualAmount { get; set; } = default!;

    public string Status { get; set; } = default!;

    public string? TxHash { get; set; }

    public string? BroadcastSenderAddress { get; set; }

    public int RetryCount { get; set; }

    public string? FailReason { get; set; }

    public string? AuditRemark { get; set; }

    public DateTime? AuditTime { get; set; }

    public DateTime? CompleteTime { get; set; }

    public DateTime CreationTime { get; set; }

    public static WithdrawOrderDto From(AbpAdmin.Collection.Entities.ColWithdrawOrder o)
    {
        return new WithdrawOrderDto
        {
            Id = o.Id,
            UserId = o.UserId,
            Currency = o.Currency.ToString(),
            NetworkName = o.NetworkName,
            ToAddress = o.ToAddress,
            Amount = CollectionAmounts.Format(o.Amount),
            Fee = CollectionAmounts.Format(o.Fee),
            ActualAmount = CollectionAmounts.Format(o.ActualAmount),
            Status = o.Status.ToString(),
            TxHash = o.TxHash,
            BroadcastSenderAddress = o.BroadcastSenderAddress,
            RetryCount = o.RetryCount,
            FailReason = o.FailReason,
            AuditRemark = o.AuditRemark,
            AuditTime = o.AuditTime,
            CompleteTime = o.CompleteTime,
            CreationTime = o.CreationTime,
        };
    }
}

/// <summary>提现表没有租户列。必须拒绝租户身份并按当前用户限制查询和撤单，否则可能操作他人资金。</summary>
[Authorize]
public class CollectionWithdrawAppService : ApplicationService
{
    private readonly WithdrawManager _withdraws;
    private readonly IDbContextProvider<CollectionDbContext> _dbContextProvider;

    public CollectionWithdrawAppService(
        WithdrawManager withdraws,
        IDbContextProvider<CollectionDbContext> dbContextProvider)
    {
        _withdraws = withdraws;
        _dbContextProvider = dbContextProvider;
    }

    public virtual async Task<WithdrawOrderDto> SubmitAsync(CreateWithdrawInput input)
    {
        CurrentTenant.AssertHost();
        var userId = CurrentUser.Id!.Value;

        if (!System.Enum.TryParse<CollectionCurrency>(input.Currency, true, out var currency))
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount).WithData("Currency", input.Currency);
        }

        var amount = CollectionAmounts.Parse(input.Amount);
        var order = await _withdraws.SubmitAsync(userId, currency, input.ToAddress, amount);
        return WithdrawOrderDto.From(order);
    }

    public virtual async Task CancelAsync(Guid id)
    {
        CurrentTenant.AssertHost();
        await _withdraws.CancelAsync(CurrentUser.Id!.Value, id);
    }

    public virtual async Task<PagedResultDto<WithdrawOrderDto>> GetMyWithdrawalsAsync(
        int skipCount, int maxResultCount, string? status = null)
    {
        CurrentTenant.AssertHost();
        var userId = CurrentUser.Id!.Value;
        if (maxResultCount <= 0 || maxResultCount > 200)
        {
            maxResultCount = 20;
        }

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var query = dbContext.WithdrawOrders.AsNoTracking().Where(o => o.UserId == userId);
        if (!string.IsNullOrEmpty(status)
            && System.Enum.TryParse<WithdrawStatus>(status, true, out var st))
        {
            query = query.Where(o => o.Status == st);
        }

        var total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(o => o.CreationTime)
            .Skip(Math.Max(0, skipCount))
            .Take(maxResultCount)
            .ToListAsync();

        return new PagedResultDto<WithdrawOrderDto>(
            total, rows.Select(WithdrawOrderDto.From).ToList());
    }
}
