using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Balances;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Collection.Services;
using AbpAdmin.Grids;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Volo.Abp.Validation;
using Xunit;

namespace AbpAdmin.Collection;

/// <summary>
/// 会员资金查询 + 资金看板聚合锁：
/// 会员端——余额两币不缺项（无行补 0）、流水按 Seq 倒序分页；
/// 看板——状态桶计数/金额、今日 UTC 口径、双侧手续费（Swept/Completed）、
/// 在途提现净额、用户余额合计按币。
/// </summary>
public class TreasuryDashboardTests : CollectionTestBase
{
    [Fact]
    public async Task Member_Balances_Fill_Both_Currencies_And_Txns_Page()
    {
        var userId = Guid.NewGuid();
        await InsertBalanceAsync(userId, CollectionCurrency.Usdt, 100m, 5m);

        var admin = GetRequiredService<CollectionBalanceAdminAppService>();
        var balances = await admin.GetMemberBalancesAsync(userId);
        balances.Items.Count.ShouldBe(2); // USDT + USDC 不缺项
        var usdt = balances.Items.Single(b => b.Currency == "Usdt");
        usdt.Balance.ShouldBe("100");
        usdt.Frozen.ShouldBe("5");
        usdt.Total.ShouldBe("105");
        var usdc = balances.Items.Single(b => b.Currency == "Usdc");
        usdc.Balance.ShouldBe("0"); // 无行补 0

        var txns = await admin.GetMemberTxnsAsync(userId, 0, 50);
        txns.TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task Member_Balance_Accounts_Page_By_User_And_Fill_Missing_Currency()
    {
        var older = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var newest = Guid.NewGuid();
        var middle = Guid.NewGuid();
        var oldest = Guid.NewGuid();
        await InsertBalanceAsync(oldest, CollectionCurrency.Usdc, 8m, 0.5m, older);
        await InsertBalanceAsync(middle, CollectionCurrency.Usdt, 4m, 2m, older.AddDays(1));
        await InsertBalanceAsync(newest, CollectionCurrency.Usdt, 10m, 1m, older.AddDays(2));
        await InsertBalanceAsync(newest, CollectionCurrency.Usdc, 3m, 0m, older.AddDays(2));

        var admin = GetRequiredService<CollectionBalanceAdminAppService>();
        var first = await admin.GetMemberBalanceAccountsAsync(0, 2);
        first.TotalCount.ShouldBe(3);
        first.Items.Select(x => x.UserId).ShouldBe([newest, middle]);
        var both = first.Items[0];
        both.UsdtBalance.ShouldBe("10");
        both.UsdtFrozen.ShouldBe("1");
        both.UsdcBalance.ShouldBe("3");
        both.UsdcFrozen.ShouldBe("0");
        both.UpdatedAt.ShouldBe(older.AddDays(2));
        var usdtOnly = first.Items[1];
        usdtOnly.UsdtBalance.ShouldBe("4");
        usdtOnly.UsdtFrozen.ShouldBe("2");
        usdtOnly.UsdcBalance.ShouldBe("0");
        usdtOnly.UsdcFrozen.ShouldBe("0");

        var second = await admin.GetMemberBalanceAccountsAsync(2, 2);
        second.Items.Count.ShouldBe(1);
        second.Items[0].UserId.ShouldBe(oldest);
        second.Items[0].UsdtBalance.ShouldBe("0");
        second.Items[0].UsdcBalance.ShouldBe("8");
        second.Items[0].UsdcFrozen.ShouldBe("0.5");
    }

    [Fact]
    public async Task Account_Grid_Sorts_And_Filters_All_Aggregated_Accounts_With_Exact_Decimals()
    {
        var oldest = Guid.NewGuid();
        var middle = Guid.NewGuid();
        var newest = Guid.NewGuid();
        var day = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await InsertBalanceAsync(oldest, CollectionCurrency.Usdt, 10.000000000000000002m, 1m, day);
        await InsertBalanceAsync(oldest, CollectionCurrency.Usdc, 6m, 3m, day.AddHours(23));
        await InsertBalanceAsync(middle, CollectionCurrency.Usdt, 10.000000000000000001m, 1m, day.AddDays(1));
        await InsertBalanceAsync(newest, CollectionCurrency.Usdt, 2m, 1m, day.AddDays(2));
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            await GetRequiredService<IIdentityUserRepository>().InsertAsync(
                new IdentityUser(oldest, "grid-member", "grid-member@example.test"));
            await uow.CompleteAsync();
        }

        var admin = GetRequiredService<CollectionBalanceAdminAppService>();
        var input = new GridQueryInput { MaxResultCount = 1 };
        (await admin.QueryMemberBalanceAccountsAsync(input)).Items.Single().UserId.ShouldBe(newest);
        input.Sort = [new() { Field = "usdtBalance", Direction = "desc" }];
        var sorted = await admin.QueryMemberBalanceAccountsAsync(input);
        sorted.TotalCount.ShouldBe(3);
        sorted.Items.Single().UserId.ShouldBe(oldest);
        sorted.Items.Single().UserName.ShouldBe("grid-member");
        sorted.Items.Single().UsdtBalance.ShouldBe("10.000000000000000002");

        input.Filters =
        [
            new() { Field = "usdtBalance", Join = "or", Conditions =
                [new() { Op = "eq", Value = "2" }, new() { Op = "eq", Value = "10.000000000000000002" }] },
            new() { Field = "usdtFrozen", Conditions = [new() { Op = "gte", Value = "1" }] }
        ];
        input.SkipCount = 1;
        var second = await admin.QueryMemberBalanceAccountsAsync(input);
        second.TotalCount.ShouldBe(2);
        second.Items.Single().UserId.ShouldBe(newest);
        second.Items.Single().UsdcBalance.ShouldBe("0");

        input.SkipCount = 0;
        input.Filters.Add(new() { Field = "usdcFrozen", Conditions = [new() { Op = "between", Value = "3", ValueTo = "4" }] });
        input.Filters.Add(new() { Field = "updatedAt", Conditions = [new() { Op = "eq", Value = "2026-01-01" }] });
        var precise = await admin.QueryMemberBalanceAccountsAsync(input);
        precise.TotalCount.ShouldBe(1);
        precise.Items.Single().UserId.ShouldBe(oldest);
        precise.Items.Single().UpdatedAt.ShouldBe(day.AddHours(23));
    }

    [Fact]
    public async Task Account_Grid_Rejects_Directory_Fields_In_Column_Filters_And_Sorts()
    {
        var admin = GetRequiredService<CollectionBalanceAdminAppService>();
        await Should.ThrowAsync<AbpValidationException>(() => admin.QueryMemberBalanceAccountsAsync(
            new GridQueryInput { Filters = [new() { Field = "email", Conditions = [new() { Op = "contains", Value = "alice" }] }] }));
        await Should.ThrowAsync<AbpValidationException>(() => admin.QueryMemberBalanceAccountsAsync(
            new GridQueryInput { Sort = [new() { Field = "userName" }] }));
    }

    [Fact]
    public async Task Account_Grid_Combines_Authorized_Identity_Matches_With_Amount_Filters_Before_Paging()
    {
        var idHit = Guid.NewGuid();
        var token = idHit.ToString("D")[..8];
        var nameHit = Guid.NewGuid();
        var emailHit = Guid.NewGuid();
        var emailLoginHit = Guid.NewGuid();
        var emailLogin = token + "@login.example.test";
        var deleted = Guid.NewGuid();
        var tenantUser = Guid.NewGuid();
        var day = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (var (id, n) in new[] { (idHit, 1), (nameHit, 2), (emailHit, 3), (deleted, 4), (tenantUser, 5), (emailLoginHit, 6) })
            await InsertBalanceAsync(id, CollectionCurrency.Usdt, n, 0m, day.AddDays(n));

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var users = GetRequiredService<IIdentityUserRepository>();
            await users.InsertAsync(new IdentityUser(nameHit, "member-" + token, "public@example.test"));
            await users.InsertAsync(new IdentityUser(emailHit, "email-user", token + "@secret.example.test"));
            await users.InsertAsync(new IdentityUser(emailLoginHit, emailLogin, emailLogin));
            var removed = await users.InsertAsync(new IdentityUser(deleted, "removed-" + token, "removed@example.test"), autoSave: true);
            await users.DeleteAsync(removed);
            await users.InsertAsync(new IdentityUser(tenantUser, "tenant-" + token, "tenant@example.test", tenantId: Guid.NewGuid()));
            await uow.CompleteAsync();
        }

        var permissions = Substitute.For<IPermissionChecker>();
        var admin = new CollectionBalanceAdminAppService(GetRequiredService<IDbContextProvider<CollectionDbContext>>(), permissions)
        {
            LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
        };
        var input = new GridQueryInput { Keyword = "  " + token.ToUpperInvariant() + "  ", MaxResultCount = 1 };
        var byId = await admin.QueryMemberBalanceAccountsAsync(input);
        byId.TotalCount.ShouldBe(1);
        byId.Items.Single().UserId.ShouldBe(idHit);
        byId.Items.Single().UserName.ShouldBeNull();

        permissions.IsGrantedAsync(IdentityPermissions.Users.Default).Returns(true);
        var byName = await admin.QueryMemberBalanceAccountsAsync(input);
        byName.TotalCount.ShouldBe(2);
        byName.Items.Single().UserId.ShouldBe(nameHit);
        var readOnlyAccount = await admin.QueryMemberBalanceAccountsAsync(new GridQueryInput { Keyword = emailLoginHit.ToString() });
        readOnlyAccount.Items.Single().UserName.ShouldBeNull();
        input.Filters = [new() { Field = "usdtBalance", Conditions = [new() { Op = "gt", Value = "1" }] }];
        (await admin.QueryMemberBalanceAccountsAsync(input)).TotalCount.ShouldBe(1);

        permissions.IsGrantedAsync(IdentityPermissions.Users.Update).Returns(true);
        var byEmail = await admin.QueryMemberBalanceAccountsAsync(input);
        byEmail.TotalCount.ShouldBe(3);
        byEmail.Items.Single().UserId.ShouldBe(emailLoginHit);
        byEmail.Items.Single().UserName.ShouldBe(emailLogin);
        input.SkipCount = 1;
        (await admin.QueryMemberBalanceAccountsAsync(input)).Items.Single().UserId.ShouldBe(emailHit);
        input.SkipCount = 2;
        (await admin.QueryMemberBalanceAccountsAsync(input)).Items.Single().UserId.ShouldBe(nameHit);
    }

    [Fact]
    public async Task Tenant_Cannot_List_Member_Balance_Accounts()
    {
        var admin = GetRequiredService<CollectionBalanceAdminAppService>();
        using var tenant = GetRequiredService<ICurrentTenant>().Change(Guid.NewGuid());
        var error = await Should.ThrowAsync<BusinessException>(() => admin.GetMemberBalanceAccountsAsync(0, 20));
        error.Code.ShouldBe(CollectionErrorCodes.HostOnly);
        var gridError = await Should.ThrowAsync<BusinessException>(() => admin.QueryMemberBalanceAccountsAsync(new GridQueryInput()));
        gridError.Code.ShouldBe(CollectionErrorCodes.HostOnly);
    }

    [Fact]
    public async Task Dashboard_Aggregates_Status_Today_Fees_And_User_Balances()
    {
        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();
        await InsertBalanceAsync(user1, CollectionCurrency.Usdt, 100m, 5m);
        await InsertBalanceAsync(user2, CollectionCurrency.Usdt, 40m, 0m);
        await InsertBalanceAsync(user2, CollectionCurrency.Usdc, 7m, 0m);

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await DbAsync();
            // 今日三笔（Swept 含手续费 / Confirmed 未挂任务=大额门持有 / 昨日一笔不计入今日）
            dbContext.DepositOrders.Add(new ColDepositOrder(Guid.NewGuid())
            {
                NetworkId = Guid.NewGuid(),
                TokenId = Guid.NewGuid(),
                UserId = user1,
                AddressId = Guid.NewGuid(),
                TxHash = "0xd1",
                LogIndex = 0,
                FromAddress = "0xa",
                ToAddress = "0xb",
                RawAmount = "1000000000000000000",
                Amount = 1m,
                Fee = 0.001m,
                ActualAmount = 0.999m,
                BlockNumber = 100,
                BlockTime = DateTime.UtcNow,
                Status = DepositOrderStatus.Swept,
                CreationTime = DateTime.UtcNow,
            });
            dbContext.DepositOrders.Add(new ColDepositOrder(Guid.NewGuid())
            {
                NetworkId = Guid.NewGuid(),
                TokenId = Guid.NewGuid(),
                UserId = user2,
                AddressId = Guid.NewGuid(),
                TxHash = "0xd2",
                LogIndex = 0,
                FromAddress = "0xa",
                ToAddress = "0xc",
                RawAmount = "2000000000000000000",
                Amount = 2m,
                Fee = 0.002m,
                ActualAmount = 1.998m,
                BlockNumber = 101,
                BlockTime = DateTime.UtcNow,
                Status = DepositOrderStatus.Confirmed, // 未挂任务 = 大额门持有
                CreationTime = DateTime.UtcNow,
            });
            // UTC 日界精确锁：今日 0 点前 1ms 排除、后 1ms 计入——窗口口径漂移（ToLocalTime/
            // 48h 粗窗）此断言即红；计入行算进 Today 计数（Today 断言随之 +1）
            var todayStart = DateTime.UtcNow.Date;
            dbContext.DepositOrders.Add(new ColDepositOrder(Guid.NewGuid())
            {
                NetworkId = Guid.NewGuid(),
                TokenId = Guid.NewGuid(),
                UserId = user2,
                AddressId = Guid.NewGuid(),
                TxHash = "0xd3",
                LogIndex = 0,
                FromAddress = "0xa",
                ToAddress = "0xc",
                RawAmount = "4000000000000000000",
                Amount = 4m,
                Fee = 0.004m,
                ActualAmount = 3.996m,
                BlockNumber = 98,
                BlockTime = DateTime.UtcNow,
                Status = DepositOrderStatus.Swept,
                CreationTime = todayStart.AddMilliseconds(-1), // 前一毫秒：排除
            });
            dbContext.DepositOrders.Add(new ColDepositOrder(Guid.NewGuid())
            {
                NetworkId = Guid.NewGuid(),
                TokenId = Guid.NewGuid(),
                UserId = user2,
                AddressId = Guid.NewGuid(),
                TxHash = "0xd4",
                LogIndex = 0,
                FromAddress = "0xa",
                ToAddress = "0xc",
                RawAmount = "100000000000000000",
                Amount = 0.1m,
                Fee = 0.0001m,
                ActualAmount = 0.0999m,
                BlockNumber = 97,
                BlockTime = DateTime.UtcNow,
                Status = DepositOrderStatus.Swept,
                CreationTime = todayStart.AddMilliseconds(1), // 后一毫秒：计入
            });
            dbContext.WithdrawOrders.Add(new ColWithdrawOrder(Guid.NewGuid())
            {
                UserId = user1,
                Currency = CollectionCurrency.Usdt,
                NetworkName = "BSC",
                ToAddress = "0x4444444444444444444444444444444444444444",
                Amount = 10m,
                Fee = 0.04m,
                ActualAmount = 9.96m,
                FeeRate = 0.004m,
                Status = WithdrawStatus.Completed,
                CompleteTime = DateTime.UtcNow,
                StatusChangedAt = DateTime.UtcNow,
                CreationTime = DateTime.UtcNow,
            });
            dbContext.WithdrawOrders.Add(new ColWithdrawOrder(Guid.NewGuid())
            {
                UserId = user2,
                Currency = CollectionCurrency.Usdt,
                NetworkName = "BSC",
                ToAddress = "0x4444444444444444444444444444444444444444",
                Amount = 20m,
                Fee = 0.08m,
                ActualAmount = 19.92m,
                FeeRate = 0.004m,
                Status = WithdrawStatus.Processing, // 在途
                StatusChangedAt = DateTime.UtcNow,
                CreationTime = DateTime.UtcNow,
            });
            await dbContext.SaveChangesAsync();
            await uow.CompleteAsync();
        }

        using (var uow2 = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var db2 = await DbAsync();
            // 同币两行留痕：看板必须只取最新（旧缺口行浮出=取最旧回归；无留痕数据测不到此路径）
            db2.VaultChecks.Add(new AbpAdmin.Collection.Entities.ColVaultCheck(Guid.NewGuid())
            {
                NetworkId = Guid.NewGuid(), TokenId = Guid.NewGuid(), Symbol = "USDT",
                RawVaultAmount = "1", VaultBalance = 90m, UserTotal = 100m, Difference = -10m,
                CheckedAt = DateTime.UtcNow.AddDays(-1),
            });
            db2.VaultChecks.Add(new AbpAdmin.Collection.Entities.ColVaultCheck(Guid.NewGuid())
            {
                NetworkId = Guid.NewGuid(), TokenId = Guid.NewGuid(), Symbol = "USDT",
                RawVaultAmount = "2", VaultBalance = 105m, UserTotal = 100m, Difference = 5m,
                CheckedAt = DateTime.UtcNow,
            });
            await db2.SaveChangesAsync();
            await uow2.CompleteAsync();
        }

        // 看板端点已移入 CollectionBalanceAdminAppService（收款查看权限位，与菜单/路由一致）
        var admin = GetRequiredService<CollectionBalanceAdminAppService>();
        var dashboard = await admin.GetDashboardAsync();

        dashboard.DepositByStatus.Single(b => b.Status == nameof(DepositOrderStatus.Swept))
            .Count.ShouldBe(3);
        dashboard.HeldDepositCount.ShouldBe(1); // Confirmed 且未挂任务
        dashboard.DepositFeeTotal.ShouldBe("0.0051"); // 只算 Swept（0.001 + 边界两笔 0.0041）
        dashboard.WithdrawByStatus.Single(b => b.Status == nameof(WithdrawStatus.Completed))
            .Count.ShouldBe(1);
        dashboard.WithdrawFeeTotal.ShouldBe("0.04"); // 只算 Completed
        dashboard.WithdrawInFlightAmount.ShouldBe("19.92"); // Processing 净额
        dashboard.DepositTodayCount.ShouldBe(3); // 边界前 1ms 排除、后 1ms 计入（UTC 日界精确）
        dashboard.WithdrawTodayCount.ShouldBe(2);

        var vault = dashboard.VaultChecks.Single(v => v.Symbol == "USDT");
        vault.VaultBalance.ShouldBe("105"); // 取最新一行（昨天的 -10 缺口不浮出）
        vault.Difference.ShouldBe("5");
        vault.UserTotal.ShouldBe("100");

        var usdtBucket = dashboard.UserBalances.Single(b => b.Currency == "Usdt");
        usdtBucket.Balance.ShouldBe("140"); // 100 + 40
        usdtBucket.Frozen.ShouldBe("5");
        dashboard.UserBalances.Single(b => b.Currency == "Usdc").Balance.ShouldBe("7");
    }

    private async Task InsertBalanceAsync(
        Guid userId, CollectionCurrency currency, decimal balance, decimal frozen, DateTime? updatedAt = null)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await DbAsync();
        dbContext.Balances.Add(new ColBalance(Guid.NewGuid())
        {
            UserId = userId,
            Currency = currency,
            Balance = balance,
            Frozen = frozen,
            UpdatedAt = updatedAt ?? DateTime.UtcNow,
        });
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
    }

    private async Task<CollectionDbContext> DbAsync()
        => await GetRequiredService<IDbContextProvider<CollectionDbContext>>().GetDbContextAsync();
}
