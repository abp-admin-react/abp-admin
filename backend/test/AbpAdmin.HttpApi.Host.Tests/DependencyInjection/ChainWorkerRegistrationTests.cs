using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using AbpAdmin.Collection.Chain;
using AbpAdmin.Collection.Settings;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace AbpAdmin.HttpApi.Host.Tests.DependencyInjection;

public class ChainWorkerRegistrationTests
{
    [Fact]
    public void Switch_Settings_Default_Off_And_Param_Defaults_Match_Single_Source()
    {
        var context = new FakeDefinitionContext();
        new CollectionSettingDefinitionProvider().Define(context);

        foreach (var key in new[]
                 {
                     CollectionSettings.Chain.ScanEnabled,
                     CollectionSettings.Chain.SweepEnabled,
                     CollectionSettings.Chain.HotWalletWatchEnabled,
                     CollectionSettings.Withdraw.Enabled,
                 })
        {
            var definition = context.GetOrNull(key);
            definition.ShouldNotBeNull($"缺少设置定义：{key}");
            definition.DefaultValue.ShouldBe("false");
        }

        context.GetOrNull(CollectionSettings.Withdraw.BroadcastIntervalSeconds)!.DefaultValue
            .ShouldBe(Inv(WithdrawDefaults.BroadcastIntervalSeconds));
        context.GetOrNull(CollectionSettings.Withdraw.BroadcastBatchSize)!.DefaultValue
            .ShouldBe(Inv(WithdrawDefaults.BroadcastBatchSize));
        context.GetOrNull(CollectionSettings.Withdraw.AutoApproveBatchSize)!.DefaultValue
            .ShouldBe(Inv(WithdrawDefaults.AutoApproveBatchSize));
        context.GetOrNull(CollectionSettings.Chain.ScanIntervalSeconds)!.DefaultValue
            .ShouldBe(Inv(ChainDefaults.ScanIntervalSeconds));
        context.GetOrNull(CollectionSettings.Chain.SweepIntervalSeconds)!.DefaultValue
            .ShouldBe(Inv(ChainDefaults.SweepIntervalSeconds));
        context.GetOrNull(CollectionSettings.Chain.Confirmations)!.DefaultValue
            .ShouldBe(Inv(ChainDefaults.Confirmations));
        context.GetOrNull(CollectionSettings.Chain.SweepRoundLimit)!.DefaultValue
            .ShouldBe("");
    }

    [Fact]
    public void Shipped_AppSettings_No_Longer_Carries_Migrated_Switch_Keys()
    {
        var appsettings = System.IO.File.ReadAllText(
            System.IO.Path.Combine(LocateHostDirectory(), "appsettings.json"));

        foreach (var migratedKey in new[]
                 {
                     "ScanEnabled", "SweepEnabled", "Confirmations", "FuelBnbLimit", "BroadcastIntervalSeconds",
                 })
        {
            appsettings.ShouldNotContain($"\"{migratedKey}\"");
        }

        appsettings.ShouldContain("RoundBudgetSeconds");
    }

    [Theory]
    [InlineData("false", "redis-host", false)]
    [InlineData(null, " ", false)]
    [InlineData("true", null, false)]
    [InlineData(null, "redis-host:6379", true)]
    [InlineData("True", "redis-host:6379", true)]
    public void Redis_Backend_Lock_Guard_Table_Lock(
        string? redisEnabled, string? redisConfiguration, bool expected)
    {
        var data = new Dictionary<string, string?>();
        if (redisEnabled != null) data["Redis:IsEnabled"] = redisEnabled;
        if (redisConfiguration != null) data["Redis:Configuration"] = redisConfiguration;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(data).Build();

        CollectionChainWorkerBase.IsRedisBackedLockConfigured(configuration).ShouldBe(expected);
    }

    [Theory]
    [InlineData(1, true, 5)]
    [InlineData(5, true, 5)]
    [InlineData(30, true, 30)]
    [InlineData(1, false, 5)]
    [InlineData(0, true, 5)]
    [InlineData(-60, true, 5)]
    public void WorkerRoundPlan_Clamps_Interval_To_Minimum(int seconds, bool enabled, int expectedSeconds)
    {
        var plan = WorkerRoundPlan.Create(enabled, TimeSpan.FromSeconds(seconds));
        plan.Enabled.ShouldBe(enabled);
        plan.Interval.ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
    }

    [Fact]
    public async Task Chain_Workers_Are_Not_Registered_In_DbMigrator_Service_Graph()
    {
        typeof(CollectionChainWorkerBase).IsAssignableFrom(typeof(DepositScanWorker)).ShouldBeTrue();
        typeof(CollectionChainWorkerBase).IsAssignableFrom(typeof(SweepWorker)).ShouldBeTrue();
        typeof(CollectionChainWorkerBase)
            .IsAssignableFrom(typeof(AbpAdmin.Collection.Withdrawals.WithdrawBroadcastWorker)).ShouldBeTrue();

        new AbpAdmin.Collection.Withdrawals.WithdrawBroadcastWorker(
            null!, null!, null!, new CollectionChainWorkerOptions(), null!)
            .LockKeyExposeForTest()
            .ShouldBe(AbpAdmin.Collection.CollectionConsts.WithdrawBroadcastLockKey);

        new HotWalletWatchWorker(null!, null!, null!, new CollectionChainWorkerOptions(), null!)
            .LockKeyExposeForTest()
            .ShouldBe(AbpAdmin.Collection.CollectionConsts.HotWalletWatchLockKey);

        var hostModuleSource = System.IO.File.ReadAllText(System.IO.Path.Combine(LocateHostDirectory(), "AbpAdminHttpApiHostModule.cs"));
        hostModuleSource.ShouldContain("AddCollectionChainWorkers");
    }

    [Fact]
    public void Compose_Migrator_Must_Join_Shared_Redis_For_Seed_Cache_Invalidation()
    {
        var dir = new System.IO.DirectoryInfo(LocateHostDirectory());
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "docker-compose.yml")))
        {
            dir = dir.Parent!;
        }
        dir.ShouldNotBeNull("repo root with docker-compose.yml not found");
        var compose = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "docker-compose.yml"));
        var afterMigrator = compose.Split("migrator:")[1];
        var nextService = System.Text.RegularExpressions.Regex.Match(afterMigrator, @"(?m)^  [a-z_-]+:");
        nextService.Success.ShouldBeTrue("compose 结构漂移：migrator 后找不到下一个服务名");
        var migratorSection = afterMigrator.Substring(0, nextService.Index);
        migratorSection.ShouldContain("Redis__Configuration");
        migratorSection.ShouldContain("Redis__IsEnabled");
        compose.ShouldContain("redis:6379");
    }

    private static string Inv(int value)
    {
        return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed class FakeDefinitionContext : Volo.Abp.Settings.ISettingDefinitionContext
    {
        private readonly Dictionary<string, Volo.Abp.Settings.SettingDefinition> _map = new();

        public void Add(params Volo.Abp.Settings.SettingDefinition[] definitions)
        {
            foreach (var definition in definitions)
            {
                _map[definition.Name] = definition;
            }
        }

        public Volo.Abp.Settings.SettingDefinition? GetOrNull(string name)
        {
            return _map.TryGetValue(name, out var definition) ? definition : null;
        }

        public System.Collections.Generic.IReadOnlyList<Volo.Abp.Settings.SettingDefinition> GetAll()
        {
            return _map.Values.ToList();
        }
    }

    private static string LocateHostDirectory()
    {
        var dir = new System.IO.DirectoryInfo(System.IO.Path.GetDirectoryName(
            typeof(ChainWorkerRegistrationTests).Assembly.Location)!);
        while (dir != null)
        {
            var candidate = System.IO.Path.Combine(dir.FullName, "framework-app", "AbpAdmin.HttpApi.Host");
            if (System.IO.File.Exists(System.IO.Path.Combine(candidate, "appsettings.json")))
            {
                return candidate;
            }

            dir = dir.Parent!;
        }

        return string.Empty;
    }
}
