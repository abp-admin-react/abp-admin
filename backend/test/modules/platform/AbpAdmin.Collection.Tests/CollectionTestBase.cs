using System;
using System.Globalization;
using System.Reflection;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Security.Claims;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AbpAdmin.Collection;

public class CollectionTestPgAssemblyContractTests
{
    [Fact]
    public void Assembly_Must_Disable_Test_Parallelization()
    {
        var behavior = typeof(CollectionTestPgAssemblyContractTests).Assembly
            .GetCustomAttribute<CollectionBehaviorAttribute>();
        behavior.ShouldNotBeNull();
        behavior.DisableTestParallelization.ShouldBeTrue();
    }
}

public abstract class CollectionTestBase : AbpAdminTestBase<CollectionTestModule>, IAsyncLifetime
{
    protected CollectionTestBase()
    {
        CultureInfo.CurrentCulture = new CultureInfo("en");
        CultureInfo.CurrentUICulture = new CultureInfo("en");
        Fakes.FakeChannelGateway.Wechat.Reset();
        Fakes.FakeChannelGateway.Alipay.Reset();
        Fakes.FakeChainPushNotifier.Reset();
    }

    public virtual async Task InitializeAsync()
    {
        using var scope = ServiceProvider.CreateScope();
        await scope.ServiceProvider
            .GetRequiredService<Volo.Abp.SettingManagement.ISettingManager>()
            .SetGlobalAsync(Settings.CollectionSettings.Withdraw.Enabled, "true");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    protected Task<CollectionDbContext> GetCollectionDbAsync() =>
        GetRequiredService<IDbContextProvider<CollectionDbContext>>().GetDbContextAsync();

    protected async Task<T> ReadInUnitOfWorkAsync<T>(Func<Task<T>> read)
    {
        var uowManager = GetRequiredService<IUnitOfWorkManager>();
        if (uowManager.Current != null)
        {
            return await read();
        }

        using var uow = uowManager.Begin();
        var result = await read();
        await uow.CompleteAsync();
        return result;
    }

    protected async Task<ColWithdrawOrder> GetOrderAsync(Guid id)
    {
        return await ReadInUnitOfWorkAsync(async () =>
        {
            var dbContext = await GetCollectionDbAsync();
            return await dbContext.WithdrawOrders.AsNoTracking().FirstAsync(o => o.Id == id);
        });
    }

    protected IDisposable UseNamedAdminPrincipal(Guid adminId) =>
        GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
            new ClaimsIdentity(new[]
            {
                new Claim(AbpClaimTypes.UserId, adminId.ToString()),
                new Claim(AbpClaimTypes.UserName, "admin"),
            }, "Testing")));

    protected async Task<(ColNetwork Network, ColToken Usdt)> SeedUsdtNetworkAsync(Func<ColNetwork> createNetwork)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var network = createNetwork();
        await dbContext.Networks.AddAsync(network);
        var usdt = new ColToken(Guid.NewGuid())
        {
            NetworkId = network.Id,
            Symbol = "USDT",
            ContractAddress = "0xusdt",
            Decimals = 18,
            MinDeposit = "10",
            IsEnabled = true,
            CreationTime = DateTime.UtcNow,
        };
        await dbContext.Tokens.AddAsync(usdt);
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
        return (network, usdt);
    }
}
