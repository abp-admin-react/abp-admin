using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Collection.Services;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp.Users;
using Xunit;

namespace AbpAdmin.Collection;

public class MyTxnsEnrichmentTests : CollectionTestBase
{
    private Guid Me => GetRequiredService<ICurrentUser>().Id!.Value;

    [Fact]
    public async Task Deposit_Row_Carries_TxHash_And_Fields_Time_Filter_Works()
    {
        var depositOrderId = Guid.NewGuid();
        var debitTxnId = Guid.NewGuid();
        var debitBusinessId = Guid.NewGuid();
        var txHash = "0xtxn-" + Guid.NewGuid().ToString("N");

        await UowAsync(async () =>
        {
            var dbContext = await GetCollectionDbAsync();
            var networkId = Guid.NewGuid();
            await dbContext.Networks.AddAsync(new ColNetwork(networkId)
            {
                Name = "BSC-TXN-" + Guid.NewGuid().ToString("N")[..8],
                ChainId = 97,
                CreationTime = DateTime.UtcNow,
            });
            await dbContext.SaveChangesAsync();
            var token = new ColToken(Guid.NewGuid())
            {
                NetworkId = networkId, Symbol = "USDT", ContractAddress = "0xtxn-usdt",
                Decimals = 18, MinDeposit = "10", IsEnabled = true, CreationTime = DateTime.UtcNow,
            };
            await dbContext.Tokens.AddAsync(token);
            await dbContext.DepositOrders.AddAsync(new ColDepositOrder(depositOrderId)
            {
                NetworkId = networkId, TokenId = token.Id, UserId = Me, AddressId = Guid.NewGuid(),
                ToAddress = "0x" + Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..8],
                FromAddress = "0x" + Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..8],
                TxHash = txHash, LogIndex = 1, RawAmount = "100000000",
                Amount = 1m, BlockNumber = 100, Status = DepositOrderStatus.Swept,
                CreationTime = DateTime.UtcNow,
            });
            await dbContext.Database.ExecuteSqlAsync($"""
                INSERT INTO "ColBalanceTxns" ("Id", "UserId", "Currency", "Action", "Amount", "BalanceAfter", "IdempotencyKey", "BusinessType", "BusinessId", "RefTxnId", "ReversedAt", "CreationTime")
                VALUES ({Guid.NewGuid()}, {Me}, {(int)CollectionCurrency.Usdt}, {BalanceActions.DepositCredit}, {1m}, {1m}, {depositOrderId.ToString("D")}, {CollectionBusinessTypes.TopUp}, {depositOrderId}, NULL, NULL, {DateTime.UtcNow})
                """);
            await dbContext.Database.ExecuteSqlAsync($"""
                INSERT INTO "ColBalanceTxns" ("Id", "UserId", "Currency", "Action", "Amount", "BalanceAfter", "IdempotencyKey", "BusinessType", "BusinessId", "RefTxnId", "ReversedAt", "CreationTime")
                VALUES ({Guid.NewGuid()}, {Me}, {(int)CollectionCurrency.Usdt}, {BalanceActions.DepositCredit}, {7m}, {7m}, {"dep-legacy-" + Guid.NewGuid().ToString("N")[..8]}, {CollectionBusinessTypes.TopUp}, {Guid.NewGuid()}, NULL, NULL, {DateTime.UtcNow})
                """);
            await dbContext.Database.ExecuteSqlAsync($"""
                INSERT INTO "ColBalanceTxns" ("Id", "UserId", "Currency", "Action", "Amount", "BalanceAfter", "IdempotencyKey", "BusinessType", "BusinessId", "RefTxnId", "ReversedAt", "CreationTime")
                VALUES ({debitTxnId}, {Me}, {(int)CollectionCurrency.Usdt}, {BalanceActions.BusinessDebit}, {-0.5m}, {0.5m}, {"biz-" + debitBusinessId.ToString("D")}, {"Order"}, {debitBusinessId}, NULL, NULL, {DateTime.UtcNow})
                """);
            await dbContext.SaveChangesAsync();
        });

        var page = await UowAsync(async () =>
        {
            var service = GetRequiredService<CollectionBalanceAppService>();
            return await service.GetMyTxnsAsync(0, 50);
        });

        page.TotalCount.ShouldBe(3);
        var deposit = page.Items.Single(t => t.Action == BalanceActions.DepositCredit && t.TxHash != null);
        deposit.TxHash.ShouldBe(txHash);
        deposit.DepositOrderId.ShouldBe(depositOrderId);
        page.Items.Count(t => t.Action == BalanceActions.DepositCredit && t.TxHash == null).ShouldBe(1);
        deposit.BusinessType.ShouldBe(CollectionBusinessTypes.TopUp);
        deposit.BusinessId.ShouldBe(depositOrderId);
        var debit = page.Items.Single(t => t.Action == BalanceActions.BusinessDebit);
        debit.BusinessType.ShouldBe("Order");
        debit.BusinessId.ShouldBe(debitBusinessId);
        debit.TxHash.ShouldBeNull();
        debit.DepositOrderId.ShouldBeNull();
        page.Items.Single(t => t.Action == BalanceActions.DepositCredit && t.TxHash == null).DepositOrderId.ShouldBeNull();

        var exact = await GetRequiredService<CollectionBalanceAppService>().GetMyTxnsAsync(0, 1, txnId: debitTxnId);
        exact.TotalCount.ShouldBe(1);
        exact.Items.ShouldHaveSingleItem().Id.ShouldBe(debitTxnId);
        var admin = GetRequiredService<CollectionBalanceAdminAppService>();
        (await admin.GetMemberTxnsAsync(Me, 0, 1, txnId: debitTxnId)).Items.ShouldHaveSingleItem().Id.ShouldBe(debitTxnId);
        (await admin.GetMemberTxnsAsync(Guid.NewGuid(), 0, 1, txnId: debitTxnId)).Items.ShouldBeEmpty();
        (await GetRequiredService<CollectionBalanceAppService>().GetMyTxnsAsync(0, 1, txnId: Guid.NewGuid())).Items.ShouldBeEmpty();

        var within = await UowAsync(async () =>
        {
            var service = GetRequiredService<CollectionBalanceAppService>();
            return await service.GetMyTxnsAsync(0, 50, fromTime: DateTime.UtcNow.AddHours(-1), toTime: DateTime.UtcNow.AddHours(1));
        });
        within.TotalCount.ShouldBe(3);
        var future = await UowAsync(async () =>
        {
            var service = GetRequiredService<CollectionBalanceAppService>();
            return await service.GetMyTxnsAsync(0, 50, fromTime: DateTime.UtcNow.AddHours(1));
        });
        future.TotalCount.ShouldBe(0);

        var boundary = DateTime.UtcNow.AddHours(1);
        await UowAsync(async () =>
        {
            var dbContext = await GetCollectionDbAsync();
            await dbContext.Database.ExecuteSqlAsync($"""
                INSERT INTO "ColBalanceTxns" ("Id", "UserId", "Currency", "Action", "Amount", "BalanceAfter", "IdempotencyKey", "BusinessType", "BusinessId", "RefTxnId", "ReversedAt", "CreationTime")
                VALUES ({Guid.NewGuid()}, {Me}, {(int)CollectionCurrency.Usdt}, {BalanceActions.DepositCredit}, {1m}, {1m}, {"boundary-" + Guid.NewGuid().ToString("N")[..8]}, {CollectionBusinessTypes.TopUp}, {Guid.NewGuid()}, NULL, NULL, {boundary})
                """);
        });
        var atFrom = await UowAsync(async () =>
        {
            var service = GetRequiredService<CollectionBalanceAppService>();
            return await service.GetMyTxnsAsync(0, 50, fromTime: boundary);
        });
        atFrom.TotalCount.ShouldBe(1);
        var atTo = await UowAsync(async () =>
        {
            var service = GetRequiredService<CollectionBalanceAppService>();
            return await service.GetMyTxnsAsync(0, 50, toTime: boundary);
        });
        atTo.TotalCount.ShouldBe(3);
    }

    [Fact]
    public async Task Withdrawal_Filter_Returns_All_Own_Actions_Without_Cross_User_Or_Business_Links()
    {
        var withdrawalId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var freezeId = Guid.NewGuid();
        await UowAsync(async () =>
        {
            var db = await GetCollectionDbAsync();
            await AddRow(freezeId, Me, BalanceActions.WithdrawFreeze, CollectionBusinessTypes.Withdraw, withdrawalId);
            await AddRow(Guid.NewGuid(), Me, BalanceActions.WithdrawUnfreeze, CollectionBusinessTypes.Withdraw, withdrawalId);
            await AddRow(Guid.NewGuid(), otherUserId, BalanceActions.WithdrawFreeze, CollectionBusinessTypes.Withdraw, withdrawalId);
            await AddRow(Guid.NewGuid(), Me, BalanceActions.BusinessDebit, "Order", withdrawalId);
            await AddRow(Guid.NewGuid(), Me, BalanceActions.WithdrawFreeze, CollectionBusinessTypes.Withdraw, Guid.NewGuid());

            async Task AddRow(Guid id, Guid userId, string action, string type, Guid businessId)
            {
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO "ColBalanceTxns" ("Id", "UserId", "Currency", "Action", "Amount", "BalanceAfter", "IdempotencyKey", "BusinessType", "BusinessId", "RefTxnId", "ReversedAt", "CreationTime")
                    VALUES ({id}, {userId}, {(int)CollectionCurrency.Usdt}, {action}, {1m}, {1m}, {id.ToString("D")}, {type}, {businessId}, NULL, NULL, {DateTime.UtcNow})
                    """);
            }
        });

        var service = GetRequiredService<CollectionBalanceAdminAppService>();
        var related = await service.GetMemberTxnsAsync(Me, 0, 20, withdrawalId: withdrawalId);
        related.TotalCount.ShouldBe(2);
        related.Items.Select(x => x.Action).OrderBy(x => x).ShouldBe(
            new[] { BalanceActions.WithdrawFreeze, BalanceActions.WithdrawUnfreeze }.OrderBy(x => x));
        (await service.GetMemberTxnsAsync(Me, 0, 20, txnId: freezeId, withdrawalId: withdrawalId))
            .Items.ShouldHaveSingleItem().Id.ShouldBe(freezeId);
        (await service.GetMemberTxnsAsync(otherUserId, 0, 20, txnId: freezeId, withdrawalId: withdrawalId)).Items.ShouldBeEmpty();
        (await service.GetMemberTxnsAsync(Me, 0, 20, withdrawalId: Guid.NewGuid())).Items.ShouldBeEmpty();
    }
}
