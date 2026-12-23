using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Entities;
using AbpAdmin.DataScopes;
using AbpAdmin.Desensitization;
using AbpAdmin.Grids;
using AbpAdmin.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace AbpAdmin.Collection.Services;

[Authorize(AbpAdmin.Collection.Permissions.CollectionPermissions.Collections.Default)]
public class CollectionBalanceAdminAppService : ApplicationService
{
    private readonly IDbContextProvider<CollectionDbContext> _dbContextProvider;
    private readonly IPermissionChecker _permissions;

    public CollectionBalanceAdminAppService(IDbContextProvider<CollectionDbContext> dbContextProvider,
        IPermissionChecker permissions)
    {
        _dbContextProvider = dbContextProvider;
        _permissions = permissions;
    }

    private sealed class AccountTotals
    {
        public Guid UserId { get; init; }
        public string? UserName { get; init; }
        public string? UserDisplayName { get; init; }
        public string? Email { get; init; }
        public bool CanViewContact { get; init; }
        public DateTime UpdatedAt { get; init; }
        public decimal UsdtBalance { get; init; }
        public decimal UsdtFrozen { get; init; }
        public decimal UsdcBalance { get; init; }
        public decimal UsdcFrozen { get; init; }
    }

    private static GridQueryDefinition<AccountTotals> AccountGrid(bool canReadDirectory, bool canReadPlainEmail)
    {
        var grid = new GridQueryDefinition<AccountTotals>()
            .SearchableField("userId", row => row.UserId, "eq", "ne")
            .Field("usdtBalance", row => row.UsdtBalance)
            .Field("usdtFrozen", row => row.UsdtFrozen)
            .Field("usdcBalance", row => row.UsdcBalance)
            .Field("usdcFrozen", row => row.UsdcFrozen)
            .Field("updatedAt", row => row.UpdatedAt);
        if (canReadDirectory)
        {
            grid.KeywordOnly(row => row.UserDisplayName);
            grid.KeywordOnly(row => row.UserName);
            if (canReadPlainEmail)
                grid.KeywordOnly(row => row.CanViewContact ? row.Email : null);
        }
        return grid;
    }

    public virtual async Task<PagedResultDto<MemberBalanceAccountDto>> GetMemberBalanceAccountsAsync(
        int skipCount, int maxResultCount)
    {
        CurrentTenant.AssertHost();
        var page = await ReadAccountPageAsync(new GridQueryInput
        {
            SkipCount = Math.Max(0, skipCount),
            MaxResultCount = maxResultCount is > 0 and <= 200 ? maxResultCount : 20
        }, false, default);
        return new PagedResultDto<MemberBalanceAccountDto>(page.TotalCount, page.Items);
    }

    [HttpPost("api/app/collection-balance-admin/member-balance-accounts/query")]
    public virtual async Task<PagedResultDto<MemberBalanceGridRowDto>> QueryMemberBalanceAccountsAsync(
        [FromBody] GridQueryInput input, CancellationToken cancellationToken = default)
    {
        CurrentTenant.AssertHost();
        return await ReadAccountPageAsync(input, true, cancellationToken);
    }

    private async Task<PagedResultDto<MemberBalanceGridRowDto>> ReadAccountPageAsync(
        GridQueryInput input, bool includeIdentity, CancellationToken cancellationToken)
    {
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var db = await _dbContextProvider.GetDbContextAsync();
        var canReadDirectory = includeIdentity && await _permissions.IsGrantedAsync(IdentityPermissions.Users.Default);
        var canReadPlainEmail = canReadDirectory && await _permissions.IsGrantedAsync(EmployeeDirectoryPermissions.ViewContact);
        var grid = AccountGrid(canReadDirectory, canReadPlainEmail);
        var balanceRows = db.Balances.AsNoTracking();
        var source = balanceRows.Select(b => new
        {
            Balance = b, UserName = (string?)null, UserDisplayName = (string?)null,
            Email = (string?)null, CanViewContact = false
        });
        if (canReadDirectory)
        {
            var scopes = await LazyServiceProvider.LazyGetRequiredService<ICurrentDataScopeProvider>().GetEmployeeScopesAsync();
            IQueryable<AccountDirectoryEntry> Directory(DataScopeSnapshot scope)
            {
                var directory = db.Set<AccountDirectoryEntry>().Where(u => u.TenantId == null && !u.IsDeleted);
                if (scope.IsAll) return directory;
                var self = scope.SelfOnly ? scope.UserId : null;
                var departments = scope.OrganizationUnitIds.ToArray();
                var members = db.Set<AccountDirectoryMembership>()
                    .Where(m => m.TenantId == null && departments.Contains(m.OrganizationUnitId));
                return directory.Where(u => u.Id == self || members.Any(m => m.UserId == u.Id));
            }
            var directory = Directory(scopes[EmployeeDirectoryPermissions.Query]);
            var contacts = scopes[EmployeeDirectoryPermissions.ViewContact];
            var contactIds = Directory(contacts).Select(u => u.Id);
            source = from balance in balanceRows
                     join user in directory on balance.UserId equals user.Id into users
                     from user in users.DefaultIfEmpty()
                     let login = (string?)user.UserName
                     let canViewContact = canReadPlainEmail && (contacts.IsAll || contactIds.Contains(balance.UserId))
                     let sensitiveLogin = login != null && (login == user.PhoneNumber ||
                         !login.StartsWith("@") && !login.EndsWith("@") && login.Length - login.Replace("@", "").Length == 1)
                     select new
                     {
                         Balance = balance,
                         UserName = !canViewContact && sensitiveLogin ? null : login,
                         UserDisplayName = user.Nickname ?? (sensitiveLogin ? null : login),
                         Email = (string?)user.Email,
                         CanViewContact = canViewContact
                     };
        }

        var accounts = source.GroupBy(row => new { row.Balance.UserId, row.UserName, row.UserDisplayName, row.Email, row.CanViewContact }).Select(g => new AccountTotals
        {
            UserId = g.Key.UserId, UserName = g.Key.UserName, UserDisplayName = g.Key.UserDisplayName, Email = g.Key.Email,
            CanViewContact = g.Key.CanViewContact,
            UpdatedAt = g.Max(row => row.Balance.UpdatedAt),
            UsdtBalance = g.Sum(row => row.Balance.Currency == CollectionCurrency.Usdt ? row.Balance.Balance : 0m),
            UsdtFrozen = g.Sum(row => row.Balance.Currency == CollectionCurrency.Usdt ? row.Balance.Frozen : 0m),
            UsdcBalance = g.Sum(row => row.Balance.Currency == CollectionCurrency.Usdc ? row.Balance.Balance : 0m),
            UsdcFrozen = g.Sum(row => row.Balance.Currency == CollectionCurrency.Usdc ? row.Balance.Frozen : 0m)
        });
        var filtered = grid.Filter(accounts, input);
        var total = await filtered.LongCountAsync(cancellationToken);
        var page = await grid.OrderBy(filtered, input, "updatedAt", true, row => row.UserId)
            .Skip(input.SkipCount).Take(input.MaxResultCount).ToListAsync(cancellationToken);
        var items = page.Select(row => new MemberBalanceGridRowDto
        {
            UserId = row.UserId,
            UserName = row.UserName,
            UserDisplayName = row.UserDisplayName,
            Email = row.Email == null || row.CanViewContact ? row.Email : StringMasker.Email(row.Email),
            UpdatedAt = row.UpdatedAt,
            UsdtBalance = CollectionAmounts.Format(row.UsdtBalance),
            UsdtFrozen = CollectionAmounts.Format(row.UsdtFrozen),
            UsdcBalance = CollectionAmounts.Format(row.UsdcBalance),
            UsdcFrozen = CollectionAmounts.Format(row.UsdcFrozen)
        }).ToList();

        await uow.CompleteAsync(cancellationToken);
        return new PagedResultDto<MemberBalanceGridRowDto>(total, items);
    }

    public virtual async Task<MemberBalancesDto> GetMemberBalancesAsync(Guid userId)
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var items = await BalanceQueries.GetBalancesAsync(dbContext, userId);
        var names = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>()
            .UserDisplayNamesAsync([userId]);
        await uow.CompleteAsync();
        return new MemberBalancesDto { Items = items, UserDisplayName = names.GetValueOrDefault(userId) };
    }

    public virtual Task<PagedResultDto<BalanceTxnDto>> GetMemberTxnsAsync(
        Guid userId, int skipCount, int maxResultCount,
        DateTime? fromTime = null, DateTime? toTime = null, Guid? txnId = null, Guid? withdrawalId = null) =>
        ReadMemberTxnsPageAsync(null, userId, skipCount, maxResultCount, fromTime, toTime, txnId, withdrawalId);

    [HttpPost("api/app/collection-balance-admin/member-txns/query")]
    public virtual Task<PagedResultDto<BalanceTxnDto>> QueryMemberTxnsAsync([FromBody] GridQueryInput grid, Guid userId, DateTime? fromTime = null, DateTime? toTime = null, Guid? txnId = null, Guid? withdrawalId = null) =>
        ReadMemberTxnsPageAsync(grid, userId, grid.SkipCount, grid.MaxResultCount, fromTime, toTime, txnId, withdrawalId);

    private async Task<PagedResultDto<BalanceTxnDto>> ReadMemberTxnsPageAsync(GridQueryInput? grid,
        Guid userId, int skipCount, int maxResultCount,
        DateTime? fromTime = null, DateTime? toTime = null, Guid? txnId = null, Guid? withdrawalId = null)
    {
        CurrentTenant.AssertHost();
        if (maxResultCount <= 0 || maxResultCount > 200)
        {
            maxResultCount = 20;
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var (total, items) = await BalanceQueries.GetTxnsAsync(
            dbContext, userId, skipCount, maxResultCount, fromTime, toTime, txnId, withdrawalId, grid);
        await uow.CompleteAsync();
        return new PagedResultDto<BalanceTxnDto>(total, items);
    }

    public virtual async Task<TreasuryDashboardDto> GetDashboardAsync()
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var todayStart = Clock.Now.Date;

        var deposits = await dbContext.DepositOrders.AsNoTracking()
            .GroupBy(o => o.Status)
            .Select(g => new StatusBucketDto
            {
                Status = g.Key.ToString(),
                Count = g.Count(),
                Total = CollectionAmounts.Format(g.Sum(o => o.Amount ?? 0m)),
            })
            .ToListAsync();
        var withdrawRows = await dbContext.WithdrawOrders.AsNoTracking()
            .GroupBy(o => new { o.Status, o.Currency })
            .Select(g => new
            {
                g.Key.Status,
                g.Key.Currency,
                Count = g.Count(),
                Total = g.Sum(o => o.Amount),
            })
            .ToListAsync();
        var withdraws = withdrawRows.Select(g => new StatusBucketDto
        {
            Status = g.Status.ToString(),
            Currency = g.Currency.ToString(),
            Count = g.Count,
            Total = CollectionAmounts.Format(g.Total),
        }).ToList();

        var depositToday = await dbContext.DepositOrders.AsNoTracking()
            .Where(o => o.CreationTime >= todayStart)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Total = g.Sum(o => o.Amount ?? 0m) })
            .FirstOrDefaultAsync();
        var withdrawTodayRows = await dbContext.WithdrawOrders.AsNoTracking()
            .Where(o => o.CreationTime >= todayStart)
            .GroupBy(o => o.Currency)
            .Select(g => new { g.Key, Count = g.Count(), Total = g.Sum(o => o.Amount) })
            .ToListAsync();
        var withdrawFeeRows = await dbContext.WithdrawOrders.AsNoTracking()
            .Where(o => o.Status == WithdrawStatus.Completed)
            .GroupBy(o => o.Currency)
            .Select(g => new { g.Key, Total = g.Sum(o => o.Fee) })
            .ToListAsync();
        var inFlightRows = await dbContext.WithdrawOrders.AsNoTracking()
            .Where(o => o.Status == WithdrawStatus.Processing
                        || o.Status == WithdrawStatus.Broadcasting
                        || o.Status == WithdrawStatus.BroadcastFailed)
            .GroupBy(o => o.Currency)
            .Select(g => new { g.Key, Total = g.Sum(o => o.ActualAmount) })
            .ToListAsync();
        var depositFee = await dbContext.DepositOrders.AsNoTracking()
            .Where(o => o.Status == DepositOrderStatus.Swept)
            .SumAsync(o => (decimal?)o.Fee);

        var balanceRows = await dbContext.Balances.AsNoTracking()
            .GroupBy(b => b.Currency)
            .Select(g => new { Currency = g.Key, Balance = g.Sum(b => b.Balance), Frozen = g.Sum(b => b.Frozen) })
            .ToListAsync();
        var userBalances = balanceRows.Select(g => new UserBalanceBucketDto
        {
            Currency = g.Currency.ToString(),
            Balance = CollectionAmounts.Format(g.Balance),
            Frozen = CollectionAmounts.Format(g.Frozen),
        }).ToList();

        var latestChecks = await dbContext.VaultChecks.AsNoTracking()
            .GroupBy(v => v.Symbol)
            .Select(g => g.OrderByDescending(x => x.CheckedAt).ThenBy(x => x.Id).First())
            .ToListAsync();
        var vaultChecks = latestChecks.Select(v => new VaultCheckLatestDto
        {
            Symbol = v.Symbol,
            VaultBalance = CollectionAmounts.Format(v.VaultBalance),
            UserTotal = CollectionAmounts.Format(v.UserTotal),
            Difference = CollectionAmounts.Format(v.Difference),
            ReconciliationStatus = v.ReconciliationStatus.ToString(),
            ReferenceBlock = v.ReferenceBlock,
            ReferenceVaultAddress = v.ReferenceVaultAddress,
            PendingCredit = CollectionAmounts.FormatNullable(v.PendingCredit),
            PostedAfterBlock = CollectionAmounts.FormatNullable(v.PostedAfterBlock),
            ReconciledDifference = CollectionAmounts.FormatNullable(v.ReconciledDifference),
            CheckedAt = v.CheckedAt,
        }).ToList();

        var held = await dbContext.DepositOrders.AsNoTracking()
            .Where(o => o.Status == DepositOrderStatus.Confirmed && o.SweepTaskId == null && !o.ManuallyReleased)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Total = g.Sum(o => o.Amount ?? 0m) })
            .FirstOrDefaultAsync();
        await uow.CompleteAsync();

        return new TreasuryDashboardDto
        {
            GeneratedAt = Clock.Now,
            DepositByStatus = deposits,
            WithdrawByStatus = withdraws,
            HeldDepositCount = held?.Count ?? 0,
            HeldDepositTotal = CollectionAmounts.Format(held?.Total ?? 0m),
            DepositTodayCount = depositToday?.Count ?? 0,
            DepositTodayAmount = CollectionAmounts.Format(depositToday?.Total ?? 0m),
            WithdrawTodayCount = withdrawTodayRows.Sum(row => row.Count),
            WithdrawTodayAmount = SingleCurrencyAmount(withdrawTodayRows.Select(row => (row.Key.ToString(), row.Total))),
            DepositFeeTotal = CollectionAmounts.Format(depositFee ?? 0m),
            WithdrawFeeTotal = SingleCurrencyAmount(withdrawFeeRows.Select(row => (row.Key.ToString(), row.Total))),
            WithdrawFees = withdrawFeeRows.Select(row => new CurrencyAmountDto
            {
                Currency = row.Key.ToString(),
                Amount = CollectionAmounts.Format(row.Total),
            }).ToList(),
            WithdrawInFlightAmount = SingleCurrencyAmount(inFlightRows.Select(row => (row.Key.ToString(), row.Total))),
            WithdrawInFlight = inFlightRows.Select(row => new CurrencyAmountDto
            {
                Currency = row.Key.ToString(),
                Amount = CollectionAmounts.Format(row.Total),
            }).ToList(),
            UserBalances = userBalances,
            VaultChecks = vaultChecks,
        };
    }

    private static string SingleCurrencyAmount(IEnumerable<(string Currency, decimal Amount)> rows)
    {
        var list = rows.ToList();
        if (list.Count > 1)
        {
            return "0";
        }

        return CollectionAmounts.Format(list.Count == 0 ? 0m : list[0].Amount);
    }
}

public class MemberBalancesDto : ListResultDto<MyBalanceDto>
{
    public string? UserDisplayName { get; set; }
}

public class MemberBalanceAccountDto
{
    public Guid UserId { get; set; }

    public string UsdtBalance { get; set; } = "0";

    public string UsdtFrozen { get; set; } = "0";

    public string UsdcBalance { get; set; } = "0";

    public string UsdcFrozen { get; set; } = "0";

    public DateTime UpdatedAt { get; set; }
}

public class MemberBalanceGridRowDto : MemberBalanceAccountDto
{
    public string? UserName { get; set; }
    public string? UserDisplayName { get; set; }

    [Masked(MaskKindEnum.Email, PlaintextPermission = EmployeeDirectoryPermissions.ViewContact)]
    public string? Email { get; set; }
}

public class TreasuryDashboardDto
{
    public DateTime GeneratedAt { get; set; }

    public List<StatusBucketDto> DepositByStatus { get; set; } = new();

    public List<StatusBucketDto> WithdrawByStatus { get; set; } = new();

    public int HeldDepositCount { get; set; }

    public string HeldDepositTotal { get; set; } = default!;

    public int DepositTodayCount { get; set; }

    public string DepositTodayAmount { get; set; } = default!;

    public int WithdrawTodayCount { get; set; }

    public string WithdrawTodayAmount { get; set; } = default!;

    public string DepositFeeTotal { get; set; } = default!;

    public string WithdrawFeeTotal { get; set; } = default!;

    public List<CurrencyAmountDto> WithdrawFees { get; set; } = new();

    public string WithdrawInFlightAmount { get; set; } = default!;

    public List<CurrencyAmountDto> WithdrawInFlight { get; set; } = new();

    public List<UserBalanceBucketDto> UserBalances { get; set; } = new();

    public List<VaultCheckLatestDto> VaultChecks { get; set; } = new();
}

public class StatusBucketDto
{
    public string Status { get; set; } = default!;

    public string Currency { get; set; } = "";

    public int Count { get; set; }

    public string Total { get; set; } = default!;
}

public class CurrencyAmountDto
{
    public string Currency { get; set; } = default!;

    public string Amount { get; set; } = default!;
}

public class UserBalanceBucketDto
{
    public string Currency { get; set; } = default!;
    public string Balance { get; set; } = default!;
    public string Frozen { get; set; } = default!;
}

public class VaultCheckLatestDto
{
    public string Symbol { get; set; } = default!;
    public string VaultBalance { get; set; } = default!;
    public string UserTotal { get; set; } = default!;

    public string Difference { get; set; } = default!;
    public string ReconciliationStatus { get; set; } = "Legacy";
    public long? ReferenceBlock { get; set; }
    public string? ReferenceVaultAddress { get; set; }
    public string? PendingCredit { get; set; }
    public string? PostedAfterBlock { get; set; }
    public string? ReconciledDifference { get; set; }
    public DateTime CheckedAt { get; set; }
}
