using System.Collections.Generic;
using System.Threading;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Modules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.FeatureManagement;

namespace AbpAdmin.Collection;

[DependsOn(
    typeof(AbpAdminCollectionModule),
    typeof(AbpAdmin.Ledger.AbpAdminLedgerModule),
    typeof(AbpAdminTestBaseModule)
)]
public class CollectionTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var moduleStates = Substitute.For<IDeploymentModuleStateReader>();
        moduleStates.GetAsync(Arg.Any<CancellationToken>()).Returns(new DeploymentModuleSnapshot(0, initialized: true,
            new Dictionary<string, bool> { [DeploymentModuleIds.Collection] = true, [DeploymentModuleIds.Chain] = true }));
        context.Services.Replace(ServiceDescriptor.Singleton(moduleStates));

        Configure<FeatureManagementOptions>(options =>
        {
            options.SaveStaticFeaturesToDatabase = false;
            options.IsDynamicFeatureStoreEnabled = false;
        });
        Configure<PermissionManagementOptions>(options =>
        {
            options.SaveStaticPermissionsToDatabase = false;
            options.IsDynamicPermissionStoreEnabled = false;
        });

        var database = AbpAdminTestPg.GetDatabase(typeof(CollectionTestModule).Assembly);
        database.MigrateOnce("AbpAdminDbContext", () =>
        {
            using var dbContext = new AbpAdminDbContext(
                new DbContextOptionsBuilder<AbpAdminDbContext>().UseNpgsql(database.ConnectionString).Options);
            dbContext.Database.Migrate();
        });
        database.MigrateOnce("CollectionDbContext", () =>
        {
            using var dbContext = new Data.CollectionDbContext(
                new DbContextOptionsBuilder<Data.CollectionDbContext>()
                    .UseNpgsql(database.ConnectionString, npgsql =>
                    {
                        npgsql.MigrationsHistoryTable(CollectionConsts.SchemaHistoryTable);
                    })
                    .Options);
            dbContext.Database.Migrate();
        });
        database.MigrateOnce("LedgerDbContext", () =>
        {
            using var dbContext = new AbpAdmin.Ledger.Data.LedgerDbContext(
                new DbContextOptionsBuilder<AbpAdmin.Ledger.Data.LedgerDbContext>()
                    .UseNpgsql(database.ConnectionString, npgsql =>
                    {
                        npgsql.MigrationsHistoryTable(AbpAdmin.Ledger.LedgerConsts.SchemaHistoryTable);
                    })
                    .Options);
            dbContext.Database.Migrate();
        });

        context.Services.Configure<AbpDbConnectionOptions>(options =>
        {
            options.ConnectionStrings.Default = database.ConnectionString;
        });

        var testConfig = new ConfigurationBuilder()
            .AddConfiguration(context.Services.GetConfiguration())
            .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?>
            {
                ["Collection:MasterKey"] = "test-master-key",
            })
            .Build();
        context.Services.Replace(
            ServiceDescriptor.Singleton<
                Microsoft.Extensions.Configuration.IConfiguration>(testConfig));

        context.Services.AddSingleton<Channels.ICollectionChannelGateway>(Fakes.FakeChannelGateway.Wechat);
        context.Services.AddSingleton<Channels.ICollectionChannelGateway>(Fakes.FakeChannelGateway.Alipay);
        context.Services.AddSingleton<Channels.ICollectionRefundChannelGateway>(Fakes.FakeRefundChannelGateway.Instance);
        context.Services.AddSingleton<Fakes.FakeChainPushNotifier>(Fakes.FakeChainPushNotifier.Instance);
        context.Services.AddSingleton<Contracts.IChainPushNotifier>(Fakes.FakeChainPushNotifier.Instance);
    }
}
