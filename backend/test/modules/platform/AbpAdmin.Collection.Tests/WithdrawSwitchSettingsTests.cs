using System;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Collection.Services;
using AbpAdmin.Collection.Settings;
using AbpAdmin.Collection.Withdrawals;
using Shouldly;
using Volo.Abp.Settings;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Collection;

public class WithdrawSwitchSettingsTests : CollectionTestBase
{
    [Fact]
    public async Task Switch_Is_On_For_Test_Db_By_Module_Seed()
    {
        var manager = GetRequiredService<WithdrawManager>();
        (await manager.IsEnabledAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task Garbage_Value_Fails_Closed()
    {
        var settings = GetRequiredService<ISettingManager>();
        var manager = GetRequiredService<WithdrawManager>();
        try
        {
            await settings.SetGlobalAsync(CollectionSettings.Withdraw.Enabled, "garbage");
            (await manager.IsEnabledAsync()).ShouldBeFalse();

            await settings.SetGlobalAsync(CollectionSettings.Withdraw.Enabled, "FALSE");
            (await manager.IsEnabledAsync()).ShouldBeFalse();
        }
        finally
        {
            await settings.SetGlobalAsync(CollectionSettings.Withdraw.Enabled, "true");
        }
    }

    [Fact]
    public async Task Hot_Change_Takes_Effect_On_Next_Read()
    {
        var settings = GetRequiredService<ISettingManager>();
        var manager = GetRequiredService<WithdrawManager>();
        try
        {
            (await manager.IsEnabledAsync()).ShouldBeTrue();
            await settings.SetGlobalAsync(CollectionSettings.Withdraw.Enabled, "false");
            (await manager.IsEnabledAsync()).ShouldBeFalse();
        }
        finally
        {
            await settings.SetGlobalAsync(CollectionSettings.Withdraw.Enabled, "true");
        }
    }

    [Fact]
    public async Task Withdraw_Admin_Endpoint_Flips_Switch_Hotly()
    {
        var admin = GetRequiredService<CollectionWithdrawAdminAppService>();
        var manager = GetRequiredService<WithdrawManager>();
        try
        {
            await admin.SetWithdrawEnabledAsync(false);
            (await manager.IsEnabledAsync()).ShouldBeFalse();
            await admin.SetWithdrawEnabledAsync(true);
            (await manager.IsEnabledAsync()).ShouldBeTrue();
        }
        finally
        {
            await GetRequiredService<ISettingManager>()
                .SetGlobalAsync(CollectionSettings.Withdraw.Enabled, "true");
        }
    }

    [Fact]
    public async Task Chain_Admin_Endpoint_Flips_Switches_And_Status_Reflects()
    {
        var admin = GetRequiredService<Services.CollectionNetworkAdminAppService>();
        var networkAdmin = GetRequiredService<Services.CollectionNetworkAdminAppService>();
        var (network, _) = await SeedNetworkOnlyAsync();
        try
        {
            await admin.SetChainSwitchesAsync(sweepEnabled: true);
            await admin.SetChainSwitchesAsync(scanEnabled: true, hotWalletWatchEnabled: true);
            var status = await networkAdmin.GetStatusAsync(network.Id);
            status.ScanEnabled.ShouldBeTrue();
            status.SweepEnabled.ShouldBeTrue();
            status.HotWalletWatchEnabled.ShouldBeTrue();
        }
        finally
        {
            await admin.SetChainSwitchesAsync(
                scanEnabled: false, sweepEnabled: false, hotWalletWatchEnabled: false);
        }
    }

    [Fact]
    public async Task Halt_Endpoint_Flips_Hotly_And_Gates_Submission()
    {
        var admin = GetRequiredService<CollectionWithdrawAdminAppService>();
        var manager = GetRequiredService<WithdrawManager>();
        var settings = GetRequiredService<ISettingManager>();
        try
        {
            await admin.SetWithdrawHaltAsync(true);
            (await GetRequiredService<ISettingProvider>().IsTrueAsync(CollectionSettings.Withdraw.Halt))
                .ShouldBeTrue();
            await Should.ThrowAsync<Volo.Abp.BusinessException>(async () =>
            {
                using var uow = GetRequiredService<IUnitOfWorkManager>().Begin();
                await manager.SubmitAsync(Guid.NewGuid(), CollectionCurrency.Usdt,
                    "0x4444444444444444444444444444444444444444", 100m);
                await uow.CompleteAsync();
            });
        }
        finally
        {
            await settings.SetGlobalAsync(CollectionSettings.Withdraw.Halt, "false");
        }
    }

    [Fact]
    public async Task HotWallet_Status_Degrades_To_Unconfigured_When_Gateway_Cannot_Assemble()
    {
        await SeedNetworkOnlyAsync();
        var admin = GetRequiredService<CollectionWithdrawAdminAppService>();
        var status = await admin.GetHotWalletAsync();
        status.Configured.ShouldBeFalse();
    }

    private Task<(ColNetwork Network, ColToken Usdt)> SeedNetworkOnlyAsync() =>
        SeedUsdtNetworkAsync(() => new ColNetwork(Guid.NewGuid())
        {
            Name = "BSC-SW-" + Guid.NewGuid().ToString("N")[..8],
            ChainId = 97,
            NodeLogResultCap = 100,
            CreationTime = DateTime.UtcNow,
        });
}
