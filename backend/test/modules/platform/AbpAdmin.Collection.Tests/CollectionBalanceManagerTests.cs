using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Balances;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Modules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Collection;

public class CollectionBalanceManagerTests : CollectionTestBase
{
    private static readonly Guid User1 = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid User2 = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private CollectionBalanceManager Manager =>
        GetRequiredService<CollectionBalanceManager>();

    [Fact]
    public async Task Credit_Replay_Must_Match_The_Original_Beneficiary_Currency_And_Amount()
    {
        var key = $"dep-{Guid.NewGuid()}";
        var txn = await Manager.CreditAsync(User1, CollectionCurrency.Usdc, 10m, key);
        (await Manager.CreditAsync(User1, CollectionCurrency.Usdc, 10m, key)).ShouldBe(txn);
        foreach (var (user, currency, amount) in new[]
        {
            (User2, CollectionCurrency.Usdc, 10m), (User1, CollectionCurrency.Usdt, 10m),
            (User1, CollectionCurrency.Usdc, 9m),
        })
            (await Should.ThrowAsync<BusinessException>(() => Manager.CreditAsync(user, currency, amount, key)))
                .Code.ShouldBe(CollectionErrorCodes.BalanceStateConflict);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdc)).ShouldBe(10m);
        (await BalanceOfAsync(User2, CollectionCurrency.Usdc)).ShouldBe(0m);
    }

    [Fact]
    public async Task Paused_Debit_Allows_Identical_Replay_And_Reversal_Without_A_New_Debit()
    {
        await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 100m, $"dep-{Guid.NewGuid()}");
        var businessId = Guid.NewGuid();
        var txnId = await Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 30m);
        GetRequiredService<IDeploymentModuleStateReader>().GetAsync(Arg.Any<CancellationToken>())
            .Returns(new DeploymentModuleSnapshot(1, initialized: true, new Dictionary<string, bool>()));

        (await Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 30m)).ShouldBe(txnId);
        (await Should.ThrowAsync<BusinessException>(
            () => Manager.DebitAsync("Order", businessId, User2, CollectionCurrency.Usdt, 30m)))
            .Code.ShouldBe(CollectionErrorCodes.DebitConflict);
        await Manager.ReverseAsync("Order", businessId);
        (await Should.ThrowAsync<BusinessException>(
            () => Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 30m)))
            .Code.ShouldBe(DeploymentModuleErrorCodes.Disabled);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(100m);
    }

    [Fact]
    public async Task Debit_Then_Reverse_Restores_Balance_And_Allows_New_Debit()
    {
        await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 100m, $"dep-{Guid.NewGuid()}");
        var businessId = Guid.NewGuid();

        var txn = await Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 30m);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(70m);

        var debit = await Manager.FindUnreversedDebitAsync("Order", businessId);
        debit.ShouldNotBeNull();
        debit.Id.ShouldBe(txn);
        debit.Amount.ShouldBe(-30m);
        debit.BalanceAfter.ShouldBe(70m);

        await Manager.ReverseAsync("Order", businessId);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(100m);
        (await Manager.FindUnreversedDebitAsync("Order", businessId)).ShouldBeNull();

        var txn2 = await Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 30m);
        txn2.ShouldNotBe(txn);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(70m);

        (await SumTxnsAsync(User1, CollectionCurrency.Usdt)).ShouldBe(70m);
    }

    [Fact]
    public async Task Insufficient_Balance_Leaves_No_Orphan_Txn_Row()
    {
        await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 10m, $"dep-{Guid.NewGuid()}");
        var businessId = Guid.NewGuid();

        var ex = await Should.ThrowAsync<BusinessException>(
            () => Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 20m));
        ex.Code.ShouldBe(CollectionErrorCodes.InsufficientBalance);

        (await CountTxnsAsync(businessId)).ShouldBe(0);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(10m);
    }

    [Fact]
    public async Task Same_Business_Debit_Is_Idempotent_And_Conflict_When_Different()
    {
        await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 100m, $"dep-{Guid.NewGuid()}");
        var businessId = Guid.NewGuid();

        var first = await Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 30m);
        var retry = await Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 30m);
        retry.ShouldBe(first);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(70m);

        var ex = await Should.ThrowAsync<BusinessException>(
            () => Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 40m));
        ex.Code.ShouldBe(CollectionErrorCodes.DebitConflict);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(70m);
    }

    [Fact]
    public async Task Reverse_Is_Idempotent_And_NoOp_Without_Debit()
    {
        await Manager.ReverseAsync("Order", Guid.NewGuid());

        await Manager.CreditAsync(User1, CollectionCurrency.Usdc, 50m, $"dep-{Guid.NewGuid()}");
        var businessId = Guid.NewGuid();
        await Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdc, 20m);

        await Manager.ReverseAsync("Order", businessId);
        await Manager.ReverseAsync("Order", businessId);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdc)).ShouldBe(50m);

        var reverses = await CountReversesAsync(businessId);
        reverses.ShouldBe(1);
    }

    [Fact]
    public async Task Concurrent_Reverse_Credits_Back_Only_Once()
    {
        await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 100m, $"dep-{Guid.NewGuid()}");
        var businessId = Guid.NewGuid();
        await Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 40m);

        await Task.WhenAll(
            ReverseInNewScopeAsync(businessId),
            ReverseInNewScopeAsync(businessId));

        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(100m);
        (await CountReversesAsync(businessId)).ShouldBe(1);
    }

    [Fact]
    public async Task Dual_Currency_Balances_Are_Independent()
    {
        await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 10m, $"dep-u-{Guid.NewGuid()}");
        await Manager.CreditAsync(User1, CollectionCurrency.Usdc, 20m, $"dep-c-{Guid.NewGuid()}");
        var businessId = Guid.NewGuid();

        var ex = await Should.ThrowAsync<BusinessException>(
            () => Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdc, 25m));
        ex.Code.ShouldBe(CollectionErrorCodes.InsufficientBalance);

        var ok = await Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 10m);
        ok.ShouldNotBe(Guid.Empty);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(0m);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdc)).ShouldBe(20m);

        var fiat = await Should.ThrowAsync<BusinessException>(
            () => Manager.DebitAsync("Order", Guid.NewGuid(), User1, CollectionCurrency.Cny, 1m));
        fiat.Code.ShouldBe(CollectionErrorCodes.InvalidAmount);
    }

    [Fact]
    public async Task Credit_Is_Idempotent_By_Deposit_Id()
    {
        var key = $"dep-{Guid.NewGuid()}";

        var first = await Manager.CreditAsync(User2, CollectionCurrency.Usdt, 12.5m, key);
        var again = await Manager.CreditAsync(User2, CollectionCurrency.Usdt, 12.5m, key);
        again.ShouldBe(first);
        (await BalanceOfAsync(User2, CollectionCurrency.Usdt)).ShouldBe(12.5m);
    }

    [Fact]
    public async Task ListCredited_Advances_Cursor_And_Rescans_Recent_Skipped()
    {
        var a = await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 1m, $"dep-{Guid.NewGuid()}");
        var b = await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 2m, $"dep-{Guid.NewGuid()}");

        var batch1 = await Manager.ListCreditedAsync(0, 1);
        batch1.Items.Count.ShouldBe(1);
        batch1.Cursor.ShouldBe(SeqOf(a));

        var batch2 = await Manager.ListCreditedAsync(batch1.Cursor, 10);
        batch2.Items.Select(i => i.BalanceTxnId).ShouldContain(b);
        batch2.Items.Select(i => i.BalanceTxnId).ShouldContain(a);
        var cursor2 = batch2.Cursor;
        cursor2.ShouldBe(SeqOf(b));

        var rescan = await Manager.ListCreditedAsync(cursor2, 10);
        rescan.Items.Select(i => i.BalanceTxnId).ShouldContain(a);
        rescan.Items.Select(i => i.BalanceTxnId).ShouldContain(b);

        var latest = await Manager.ListCreditedAsync(cursor2, 1);
        latest.Items.Single().BalanceTxnId.ShouldBe(b);
        latest.RescanBeforeSeq.ShouldBe(SeqOf(b));
        var c = await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 1m, $"dep-{Guid.NewGuid()}");
        var older = await Manager.ListCreditedAsync(cursor2, 1, latest.RescanBeforeSeq);
        older.Items.Select(t => t.BalanceTxnId).ShouldBe(new[] { a, c });
        var end = await Manager.ListCreditedAsync(older.Cursor, 1, older.RescanBeforeSeq);
        end.RescanBeforeSeq.ShouldBe(0);
        (await Manager.ListCreditedAsync(end.Cursor, 1, end.RescanBeforeSeq)).Items.Single().BalanceTxnId.ShouldBe(c);

        await Manager.DebitAsync("Order", Guid.NewGuid(), User1, CollectionCurrency.Usdt, 0.5m);
        var after = await Manager.ListCreditedAsync(0, 100);
        after.Items.Count(i => i.BalanceTxnId == a || i.BalanceTxnId == b).ShouldBe(2);
    }


    [Fact]
    public async Task Debit_Joins_Ambient_Transaction_And_Rolls_Back_With_It()
    {
        await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 100m, $"dep-{Guid.NewGuid()}");
        var businessId = Guid.NewGuid();

        var uowManager = GetRequiredService<IUnitOfWorkManager>();
        using (var uow = uowManager.Begin(requiresNew: true, isTransactional: true))
        {
            await Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 30m);
            await uow.RollbackAsync();
        }

        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(100m);
        (await CountTxnsAsync(businessId)).ShouldBe(0);

        using (var uow = uowManager.Begin(requiresNew: true, isTransactional: true))
        {
            await Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 30m);
            await uow.CompleteAsync();
        }

        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(70m);
        (await CountTxnsAsync(businessId)).ShouldBe(1);
    }

    [Fact]
    public async Task Debit_Rejects_NonTransactional_Ambient_Uow()
    {
        await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 10m, $"dep-{Guid.NewGuid()}");
        var businessId = Guid.NewGuid();

        using var ambient = GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: false);
        var ex = await Should.ThrowAsync<InvalidOperationException>(
            () => Manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, 20m));
        ex.Message.ShouldContain("transactional");

        (await CountTxnsAsync(businessId)).ShouldBe(0);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(10m);
        await ambient.CompleteAsync();
    }

    [Fact]
    public async Task Concurrent_Same_Business_Debit_Returns_One_Txn_And_Debits_Once()
    {
        await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 100m, $"dep-{Guid.NewGuid()}");
        var businessId = Guid.NewGuid();

        var results = await Task.WhenAll(
            DebitInNewScopeAsync(businessId, 30m),
            DebitInNewScopeAsync(businessId, 30m));

        results[0].ShouldBe(results[1]);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(70m);
        var rows = await ReadInUnitOfWorkAsync(async () =>
        {
            var dbContext = await GetCollectionDbAsync();
            return await dbContext.BalanceTxns.AsNoTracking()
                .CountAsync(t => t.BusinessId == businessId && t.Action == BalanceActions.BusinessDebit);
        });
        rows.ShouldBe(1);
    }

    [Fact]
    public async Task ListCredited_Does_Not_Rescan_Rows_Outside_7Day_Window()
    {
        var a = await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 1m, $"dep-{Guid.NewGuid()}");
        var b = await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 2m, $"dep-{Guid.NewGuid()}");

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetCollectionDbAsync();
            await dbContext.BalanceTxns
                .Where(t => t.Id == a)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.CreationTime, t => t.CreationTime.AddDays(-8)));
            await uow.CompleteAsync();
        }

        var batch = await Manager.ListCreditedAsync(SeqOf(b), 10);
        batch.Items.Select(i => i.BalanceTxnId).ShouldContain(b);
        batch.Items.Select(i => i.BalanceTxnId).ShouldNotContain(a);
    }

    [Fact]
    public async Task Balance_Audit_Job_Runs_Without_Exception_Healthy_Or_Corrupted()
    {
        await Manager.CreditAsync(User1, CollectionCurrency.Usdt, 5m, $"dep-{Guid.NewGuid()}");
        var handler = GetRequiredService<AbpAdmin.Collection.Jobs.BalanceAuditJobHandler>();

        (await handler.QueryMismatchesAsync()).ShouldBeEmpty();
        await handler.ExecuteAsync(new AbpAdmin.ScheduledJobs.ScheduledJobContext
        {
            ScheduledJobId = Guid.NewGuid(),
            JobType = AbpAdmin.ScheduledJobs.ScheduledJobConsts.BalanceAuditJobType,
        });

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetCollectionDbAsync();
            await dbContext.Balances
                .Where(b => b.UserId == User1 && b.Currency == CollectionCurrency.Usdt)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Balance, 999m));
            await uow.CompleteAsync();
        }

        await handler.ExecuteAsync(new AbpAdmin.ScheduledJobs.ScheduledJobContext
        {
            ScheduledJobId = Guid.NewGuid(),
            JobType = AbpAdmin.ScheduledJobs.ScheduledJobConsts.BalanceAuditJobType,
        });

        (await SumTxnsAsync(User1, CollectionCurrency.Usdt)).ShouldBe(5m);
        (await BalanceOfAsync(User1, CollectionCurrency.Usdt)).ShouldBe(999m);

        var mismatches = await handler.QueryMismatchesAsync();
        var row = mismatches.Single(r => r.UserId == User1 && r.Currency == (int)CollectionCurrency.Usdt);
        row.SumTxns.ShouldBe(5m);
        row.Balance.ShouldBe(999m);
        row.OnlyOnBalanceSide.ShouldBeFalse();
    }

    private async Task<Guid> DebitInNewScopeAsync(Guid businessId, decimal amount)
    {
        using var scope = ServiceProvider.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<CollectionBalanceManager>();
        return await manager.DebitAsync("Order", businessId, User1, CollectionCurrency.Usdt, amount);
    }

    private async Task ReverseInNewScopeAsync(Guid businessId)
    {
        using var scope = ServiceProvider.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<CollectionBalanceManager>();
        await manager.ReverseAsync("Order", businessId);
    }

    private async Task<decimal> BalanceOfAsync(Guid userId, CollectionCurrency currency)
    {
        return await ReadInUnitOfWorkAsync(async () =>
        {
            var dbContext = await GetCollectionDbAsync();
            var row = await dbContext.Balances.AsNoTracking()
                .FirstOrDefaultAsync(b => b.UserId == userId && b.Currency == currency);
            return row?.Balance ?? 0m;
        });
    }

    private async Task<decimal> SumTxnsAsync(Guid userId, CollectionCurrency currency)
    {
        return await ReadInUnitOfWorkAsync(async () =>
        {
            var dbContext = await GetCollectionDbAsync();
            return await dbContext.BalanceTxns.AsNoTracking()
                .Where(t => t.UserId == userId && t.Currency == currency)
                .SumAsync(t => t.Amount);
        });
    }

    private async Task<int> CountTxnsAsync(Guid businessId)
    {
        return await ReadInUnitOfWorkAsync(async () =>
        {
            var dbContext = await GetCollectionDbAsync();
            return await dbContext.BalanceTxns.AsNoTracking()
                .CountAsync(t => t.BusinessId == businessId);
        });
    }

    private async Task<int> CountReversesAsync(Guid businessId)
    {
        return await ReadInUnitOfWorkAsync(async () =>
        {
            var dbContext = await GetCollectionDbAsync();
            return await dbContext.BalanceTxns.AsNoTracking()
                .CountAsync(t => t.BusinessId == businessId && t.Action == BalanceActions.DebitReverse);
        });
    }

    private long SeqOf(Guid txnId)
    {
        return ReadInUnitOfWorkAsync(async () =>
        {
            var dbContext = await GetCollectionDbAsync();
            return await dbContext.BalanceTxns.AsNoTracking().Where(t => t.Id == txnId).Select(t => t.Seq).FirstAsync();
        }).GetAwaiter().GetResult();
    }
}
