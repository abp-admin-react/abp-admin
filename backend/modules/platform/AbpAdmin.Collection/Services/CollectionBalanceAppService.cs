using Microsoft.AspNetCore.Mvc;
using AbpAdmin.Grids;
using System;
using System.Threading.Tasks;
using AbpAdmin.Collection.Data;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;

namespace AbpAdmin.Collection.Services;

public class MyBalanceDto
{
    public string Currency { get; set; } = default!;

    /// <summary>稳定币金额可能有 18 位小数，使用 JSON 数字会让前端丢失精度。</summary>
    public string Balance { get; set; } = default!;

    public string Frozen { get; set; } = default!;

    public string Total { get; set; } = default!;
}

public class BalanceTxnDto
{
    public Guid Id { get; set; }

    public string Action { get; set; } = default!;

    public string Currency { get; set; } = default!;

    public string Amount { get; set; } = default!;

    public string BalanceAfter { get; set; } = default!;

    public DateTime CreationTime { get; set; }

    public string? BusinessType { get; set; }

    public Guid? BusinessId { get; set; }

    public Guid? RefTxnId { get; set; }

    public Guid? DepositOrderId { get; set; }

    public string? TxHash { get; set; }
}

/// <summary>余额和流水没有租户列，必须拒绝租户身份并按 CurrentUser.Id 查询，否则可能跨账号读取资金信息。</summary>
[Authorize]
public class CollectionBalanceAppService : ApplicationService
{
    private readonly IDbContextProvider<CollectionDbContext> _dbContextProvider;

    public CollectionBalanceAppService(
        IDbContextProvider<CollectionDbContext> dbContextProvider)
    {
        _dbContextProvider = dbContextProvider;
    }

    public virtual async Task<ListResultDto<MyBalanceDto>> GetMyBalancesAsync()
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var items = await BalanceQueries.GetBalancesAsync(dbContext, CurrentUser.Id!.Value);
        await uow.CompleteAsync();
        return new ListResultDto<MyBalanceDto>(items);
    }

    public virtual Task<PagedResultDto<BalanceTxnDto>> GetMyTxnsAsync(
        int skipCount, int maxResultCount, DateTime? fromTime = null, DateTime? toTime = null, Guid? txnId = null) =>
        ReadMyTxnsPageAsync(null, skipCount, maxResultCount, fromTime, toTime, txnId);

    [HttpPost("api/app/collection-balance/my-txns/query")]
    public virtual Task<PagedResultDto<BalanceTxnDto>> QueryMyTxnsAsync([FromBody] GridQueryInput grid, DateTime? fromTime = null, DateTime? toTime = null, Guid? txnId = null) =>
        ReadMyTxnsPageAsync(grid, grid.SkipCount, grid.MaxResultCount, fromTime, toTime, txnId);

    private async Task<PagedResultDto<BalanceTxnDto>> ReadMyTxnsPageAsync(GridQueryInput? grid,
        int skipCount, int maxResultCount, DateTime? fromTime = null, DateTime? toTime = null, Guid? txnId = null)
    {
        CurrentTenant.AssertHost();
        if (maxResultCount <= 0 || maxResultCount > 200)
        {
            maxResultCount = 20;
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var (total, items) = await BalanceQueries.GetTxnsAsync(
            dbContext, CurrentUser.Id!.Value, skipCount, maxResultCount, fromTime, toTime, txnId, null, grid);
        await uow.CompleteAsync();
        return new PagedResultDto<BalanceTxnDto>(total, items);
    }
}
