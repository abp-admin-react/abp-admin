using System;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Localization;
using AbpAdmin.Data;
using AbpAdmin.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;
using Volo.Abp.VirtualFileSystem;

namespace AbpAdmin.Collection;

[DependsOn(
    typeof(AbpAdminEntityFrameworkCoreModule),
    typeof(AbpAdminCollectionContractsModule),
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpAuthorizationModule),
    typeof(AbpLocalizationModule),
    typeof(AbpVirtualFileSystemModule)
)]
public class AbpAdminCollectionModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<CollectionDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddSingleton<Chain.ChainAlertService>(sp => new Chain.ChainAlertService(
            Array.Empty<Guid>(),
            sp.GetRequiredService<Volo.Abp.EventBus.Distributed.IDistributedEventBus>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Chain.ChainAlertService>>()));
        context.Services.AddSingleton<Chain.ChainGatewayFactory>(sp => new Chain.ChainGatewayFactory(
            new System.Net.Http.HttpClient(Chain.ChainHttpTransport.CreateHandler()),
            sp.GetRequiredService<Volo.Abp.Security.Encryption.IStringEncryptionService>(),
            Chain.AnkrBscChainGateway.DefaultEtherscanV2Endpoint,
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>(),
            sp.GetRequiredService<IServiceScopeFactory>()));

        AddPrivateProviderClient(context.Services, Chain.ChainProviderProbe.HttpClientName, 16 * 1024);
        AddPrivateProviderClient(context.Services, Chain.BscDepositProviderClient.HttpClientName, 4 * 1024 * 1024);

        Configure<AbpAuditingOptions>(options =>
        {
            options.IgnoredTypes.Add(typeof(Services.ConfigureAnkrInput));
            options.IgnoredTypes.Add(typeof(Services.AddNetworkApiKeyInput));
            options.IgnoredTypes.Add(typeof(Services.TestNodeCredentialInput));
            options.IgnoredTypes.Add(typeof(Services.SaveScanProviderInput));
            options.IgnoredTypes.Add(typeof(Services.TestScanProviderInput));
            options.IgnoredTypes.Add(typeof(Services.TestScanBalanceInput));
            options.IgnoredTypes.Add(typeof(Services.ConfigureTransactionRpcInput));
        });

        var configuration = context.Services.GetConfiguration();
        var (historySchema, _) = AbpAdmin.EntityFrameworkCore.MigrationHistorySchemaResolver.Resolve(
            configuration.GetConnectionString(CollectionConsts.ConnectionStringName)
            ?? string.Empty);
        CollectionDbSchemaMigrator.HistorySchema = historySchema;
        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure<CollectionDbContext>(contextOptions =>
            {
                contextOptions.UseNpgsql(npgsql =>
                {
                    npgsql.MigrationsHistoryTable(CollectionConsts.SchemaHistoryTable, historySchema);
                });
            });
        });

        context.Services.AddTransient<IAbpAdminDbSchemaMigrator, CollectionDbSchemaMigrator>();

        context.Services.AddTransient<Contracts.ICollectionIntegrationService, CollectionIntegrationService>();
        context.Services.AddTransient<CollectionIntegrationService>();
        context.Services.AddTransient<ICollectionRefundService, Payments.CollectionRefundService>();
        context.Services.AddTransient<Payments.CollectionRefundService>();

        Configure<AbpAspNetCoreMvcOptions>(options =>
        {
            options.ConventionalControllers.Create(typeof(AbpAdminCollectionModule).Assembly);
        });

        Configure<AbpVirtualFileSystemOptions>(options =>
        {
            options.FileSets.AddEmbedded<AbpAdminCollectionModule>();
        });

        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Add<CollectionResource>("en")
                .AddVirtualJson("/Localization/Collection");

            options.Resources
                .Get<EasyAbp.Abp.SettingUi.Localization.SettingUiResource>()
                .AddVirtualJson("/Localization/Collection");
        });

        Configure<Volo.Abp.Localization.ExceptionHandling.AbpExceptionLocalizationOptions>(options =>
        {
            options.MapCodeNamespace("AbpAdmin.Collection", typeof(CollectionResource));
        });
    }

    private static void AddPrivateProviderClient(IServiceCollection services, string name, int maxResponseBytes)
    {
        Chain.ChainHttpTransport.AddClient(services, name)
            .ConfigureHttpClient(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(8);
                client.MaxResponseContentBufferSize = maxResponseBytes;
            })
            .AddHttpMessageHandler(() => new Chain.PrivateChainEndpointHandler());
    }
}
