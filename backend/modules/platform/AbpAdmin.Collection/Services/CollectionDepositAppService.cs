using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Chain;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;

namespace AbpAdmin.Collection.Services;

public class MyDepositAddressDto
{
    public string Address { get; set; } = default!;

    public bool DepositEnabled { get; set; }

    public string? Notice { get; set; }

    public int? EstimatedArrivalMinutes { get; set; }
}

public class MyDepositDto
{
    public string TxHash { get; set; } = default!;

    public string Symbol { get; set; } = default!;

    public string? Amount { get; set; }

    public string RawAmount { get; set; } = default!;

    public string Status { get; set; } = default!;

    public long BlockNumber { get; set; }

    public DateTime CreationTime { get; set; }
}

/// <summary>充值记录没有租户列。必须限制为宿主用户并按当前用户查询，否则会泄露其他用户的充值地址和进款记录。</summary>
[Authorize]
public class CollectionDepositAppService : ApplicationService
{
    private readonly IDbContextProvider<CollectionDbContext> _dbContextProvider;
    private readonly DepositAddressManager _depositAddressManager;

    public CollectionDepositAppService(
        IDbContextProvider<CollectionDbContext> dbContextProvider,
        DepositAddressManager depositAddressManager)
    {
        _dbContextProvider = dbContextProvider;
        _depositAddressManager = depositAddressManager;
    }

    public virtual async Task<MyDepositAddressDto> GetMyDepositAddressAsync()
    {
        CurrentTenant.AssertHost();
        var (address, enabled, notice, estimatedArrivalMinutes) =
            await _depositAddressManager.GetBscAddressForDepositAsync(CurrentUser.Id!.Value);
        return new MyDepositAddressDto
        {
            Address = address,
            DepositEnabled = enabled,
            Notice = notice,
            EstimatedArrivalMinutes = estimatedArrivalMinutes,
        };
    }

    public virtual async Task<PagedResultDto<MyDepositDto>> GetMyDepositOrdersAsync(int skipCount, int maxResultCount)
    {
        CurrentTenant.AssertHost();
        var userId = CurrentUser.Id!.Value;
        if (maxResultCount <= 0 || maxResultCount > 100)
        {
            maxResultCount = 20;
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var query = dbContext.DepositOrders.AsNoTracking()
            .Where(o => o.UserId == userId);

        var total = await query.CountAsync();
        var symbols = await dbContext.Tokens.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Symbol);
        var items = await query
            .OrderByDescending(o => o.CreationTime)
            .Skip(Math.Max(0, skipCount))
            .Take(maxResultCount)
            .ToListAsync();

        await uow.CompleteAsync();
        return new PagedResultDto<MyDepositDto>(
            total,
            items.Select(o => new MyDepositDto
            {
                TxHash = o.TxHash,
                Symbol = symbols.TryGetValue(o.TokenId, out var s) ? s : "?",
                Amount = o.Amount == null ? null : CollectionAmounts.Format(o.Amount.Value),
                RawAmount = o.RawAmount,
                Status = o.Status.ToString(),
                BlockNumber = o.BlockNumber,
                CreationTime = o.CreationTime,
            }).ToList());
    }
}
