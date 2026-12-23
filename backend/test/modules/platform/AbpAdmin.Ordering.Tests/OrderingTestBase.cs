using System.Globalization;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Extensions.DependencyInjection.Extensions;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Modules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.FeatureManagement;

namespace AbpAdmin.Ordering;

[DependsOn(
    typeof(AbpAdminOrderingModule),
    typeof(AbpAdminTestBaseModule)
)]
public class OrderingTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var moduleStates = Substitute.For<IDeploymentModuleStateReader>();
        moduleStates.GetAsync(Arg.Any<CancellationToken>()).Returns(new DeploymentModuleSnapshot(0, initialized: true,
            new Dictionary<string, bool> { [DeploymentModuleIds.Orders] = true, [DeploymentModuleIds.Collection] = true }));
        context.Services.Replace(ServiceDescriptor.Singleton(moduleStates));
        context.Services.Replace(ServiceDescriptor.Singleton(new DeploymentModuleRegistry([
            new OrderingDeploymentModuleDefinitionProvider(),
            new Collection.CollectionDeploymentModuleDefinitionProvider(),
        ])));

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

        var database = AbpAdminTestPg.GetDatabase(typeof(OrderingTestModule).Assembly);
        database.MigrateOnce("AbpAdminDbContext", () =>
        {
            using var dbContext = new AbpAdminDbContext(
                new DbContextOptionsBuilder<AbpAdminDbContext>().UseNpgsql(database.ConnectionString).Options);
            dbContext.Database.Migrate();
        });
        database.MigrateOnce("OrderingDbContext", () =>
        {
            using var dbContext = new Data.OrderingDbContext(
                new DbContextOptionsBuilder<Data.OrderingDbContext>()
                    .UseNpgsql(database.ConnectionString, npgsql =>
                    {
                        npgsql.MigrationsHistoryTable(OrderingConsts.SchemaHistoryTable);
                    })
                    .Options);
            dbContext.Database.Migrate();
        });

        context.Services.Configure<AbpDbConnectionOptions>(options =>
        {
            options.ConnectionStrings.Default = database.ConnectionString;
        });
    }
}

[DependsOn(typeof(OrderingTestModule))]
public class OrderingStubTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton
            <AbpAdmin.Collection.Contracts.ICollectionIntegrationService, Stubs.StubCollectionIntegrationService>());
    }
}

[DependsOn(
    typeof(OrderingTestModule),
    typeof(Collection.AbpAdminCollectionModule)
)]
public class SharedTransactionTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var database = AbpAdminTestPg.GetDatabase(typeof(OrderingTestModule).Assembly);
        database.MigrateOnce("CollectionDbContext", () =>
        {
            using var dbContext = new Collection.Data.CollectionDbContext(
                new DbContextOptionsBuilder<Collection.Data.CollectionDbContext>()
                    .UseNpgsql(database.ConnectionString, npgsql =>
                    {
                        npgsql.MigrationsHistoryTable(Collection.CollectionConsts.SchemaHistoryTable);
                    })
                    .Options);
            dbContext.Database.Migrate();
        });
    }
}

public abstract class OrderingTestBase : AbpAdminTestBase<OrderingTestModule>
{
    protected OrderingTestBase()
    {
        CultureInfo.CurrentCulture = new CultureInfo("en");
        CultureInfo.CurrentUICulture = new CultureInfo("en");
    }
}

public abstract class OrderingStubTestBase : AbpAdminTestBase<OrderingStubTestModule>
{
    protected OrderingStubTestBase()
    {
        CultureInfo.CurrentCulture = new CultureInfo("en");
        CultureInfo.CurrentUICulture = new CultureInfo("en");
    }

    protected Stubs.StubCollectionIntegrationService Stub =>
        (Stubs.StubCollectionIntegrationService)GetRequiredService<AbpAdmin.Collection.Contracts.ICollectionIntegrationService>();
}
