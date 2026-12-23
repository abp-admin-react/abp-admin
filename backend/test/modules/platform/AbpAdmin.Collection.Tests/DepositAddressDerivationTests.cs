using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Chain;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Modules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Collection;

public class DepositAddressDerivationTests : CollectionTestBase
{
    private static readonly Guid User1 = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid User2 = Guid.Parse("88888888-8888-8888-8888-888888888888");

    private async Task<Guid> SeedNetworkAsync(bool scanRan)
    {
        var encryptor = GetRequiredService<Volo.Abp.Security.Encryption.IStringEncryptionService>();
        var cipher = HdKeyService.Protect(
            "test test test test test test test test test test test test", "test-master-key", encryptor);

        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var network = new ColNetwork(Guid.NewGuid())
        {
            Name = "BSC-" + Guid.NewGuid().ToString("N")[..8],
            ChainId = 97,
            MnemonicCipher = cipher,
            CreationTime = DateTime.Now,
        };
        await dbContext.Networks.AddAsync(network);
        await dbContext.Tokens.AddAsync(new ColToken(Guid.NewGuid())
        {
            NetworkId = network.Id, Symbol = "USDT", ContractAddress = "0xusdt",
            Decimals = 18, MinDeposit = "10", IsEnabled = true,
            LastScannedBlock = scanRan ? 100 : null,
            CreationTime = DateTime.Now,
        });
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
        return network.Id;
    }

    private DepositAddressManager NewManager()
    {
        return GetRequiredService<DepositAddressManager>().WithMasterKey("test-master-key");
    }

    [Fact]
    public async Task Paused_Chain_Declines_Resending_Or_Deriving_Addresses_Without_Removing_The_Old_Record()
    {
        var networkId = await SeedNetworkAsync(scanRan: true);
        var manager = NewManager();
        var original = await manager.GetOrDeriveAsync(networkId, User1);
        GetRequiredService<IDeploymentModuleStateReader>().GetAsync(Arg.Any<CancellationToken>())
            .Returns(new DeploymentModuleSnapshot(1, initialized: true, new Dictionary<string, bool>()));

        (await Should.ThrowAsync<BusinessException>(() => manager.GetOrDeriveAsync(networkId, User1)))
            .Code.ShouldBe(DeploymentModuleErrorCodes.Disabled);
        (await Should.ThrowAsync<BusinessException>(() => manager.GetOrDeriveAsync(networkId, User2)))
            .Code.ShouldBe(DeploymentModuleErrorCodes.Disabled);
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var db = await GetCollectionDbAsync();
        var stored = await db.DepositAddresses.AsNoTracking().SingleAsync(row => row.NetworkId == networkId);
        stored.Address.ShouldBe(original.Address);
        stored.UserId.ShouldBe(User1);
        await uow.CompleteAsync();
    }

    [Fact]
    public async Task Concurrent_Derivation_Assigns_Distinct_Indexes()
    {
        var networkId = await SeedNetworkAsync(scanRan: true);

        var addresses = await Task.WhenAll(
            DeriveInNewScopeAsync(networkId, User1),
            DeriveInNewScopeAsync(networkId, User2));

        addresses[0].ShouldNotBe(addresses[1]);

        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
        var dbContext = await GetCollectionDbAsync();
        var rows = await dbContext.DepositAddresses
            .Where(a => a.NetworkId == networkId)
            .OrderBy(a => a.AddressIndex)
            .ToListAsync();
        await uow.CompleteAsync();

        rows.Count.ShouldBe(2);
        rows[0].AddressIndex.ShouldNotBe(rows[1].AddressIndex);
        rows[0].AddressIndex.ShouldBeGreaterThanOrEqualTo(HdKeyService.FirstUserAddressIndex);
    }

    [Fact]
    public async Task Derivation_Refused_Until_Scan_Has_Run()
    {
        var networkId = await SeedNetworkAsync(scanRan: false);
        var manager = NewManager();

        await Should.ThrowAsync<BusinessException>(() => manager.GetOrDeriveAsync(networkId, User1));

        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin())
        {
            var dbContext = await GetCollectionDbAsync();
            await dbContext.DepositAddresses.AddAsync(new ColDepositAddress(Guid.NewGuid())
            {
                UserId = User2, NetworkId = networkId,
                Address = "0x" + (Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"))[..40],
                AddressIndex = 2, CreationTime = DateTime.Now,
            });
            await dbContext.SaveChangesAsync();
            await uow.CompleteAsync();
        }

        var (address, enabled, notice) = await manager.GetOrDeriveAsync(networkId, User2);
        address.ShouldNotBeNullOrEmpty();
        enabled.ShouldBeFalse();
        notice.ShouldNotBeNull();
    }

    private async Task<string> DeriveInNewScopeAsync(Guid networkId, Guid userId)
    {
        using var scope = ServiceProvider.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<DepositAddressManager>()
            .WithMasterKey("test-master-key");
        return (await manager.GetOrDeriveAsync(networkId, userId)).Address;
    }
}
