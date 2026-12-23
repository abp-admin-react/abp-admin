using System;
using System.Linq;
using AbpAdmin.Collection.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AbpAdmin.Collection.Chain;

public class CollectionChainWorkerOptions
{

    public string? EtherscanV2Endpoint { get; set; } = AnkrBscChainGateway.DefaultEtherscanV2Endpoint;

    public Guid[] AlertRecipientUserIds { get; set; } = Array.Empty<Guid>();

    public int ChainRoundBudgetSeconds { get; set; } = 240;

    public int WithdrawRoundBudgetSeconds { get; set; } = 120;

    internal ChainRuntimeSettingsDto ToRuntimeSettings() => new()
    {
        ChainRoundBudgetSeconds = ChainRoundBudgetSeconds,
        WithdrawRoundBudgetSeconds = WithdrawRoundBudgetSeconds,
        AlertRecipientUserIds = AlertRecipientUserIds,
    };

    public static CollectionChainWorkerOptions FromConfiguration(IConfiguration configuration)
    {
        var options = new CollectionChainWorkerOptions
        {
            AlertRecipientUserIds = (configuration[Settings.CollectionSettings.Host.AlertRecipientUserIds] ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => Guid.TryParse(x, out var g) ? g : Guid.Empty)
                .Where(g => g != Guid.Empty)
                .ToArray(),
        };
        options.EtherscanV2Endpoint =
            configuration[Settings.CollectionSettings.Host.EtherscanV2Endpoint] ?? options.EtherscanV2Endpoint;
        options.ChainRoundBudgetSeconds = configuration.GetValue(
            Settings.CollectionSettings.Host.ChainRoundBudgetSeconds, options.ChainRoundBudgetSeconds);
        options.WithdrawRoundBudgetSeconds = configuration.GetValue(
            Settings.CollectionSettings.Host.WithdrawRoundBudgetSeconds, options.WithdrawRoundBudgetSeconds);
        return options;
    }
}

public static class CollectionChainWorkersCollectionExtensions
{
    public static IServiceCollection AddCollectionChainWorkers(
        this IServiceCollection services, IConfiguration configuration)
    {
        var options = CollectionChainWorkerOptions.FromConfiguration(configuration);

        services.AddSingleton(options);
        services.AddSingleton<ChainAlertService>(sp => new ChainAlertService(
            options.AlertRecipientUserIds,
            sp.GetRequiredService<Volo.Abp.EventBus.Distributed.IDistributedEventBus>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ChainAlertService>>(),
            sp.GetRequiredService<IServiceScopeFactory>()));
        services.AddHostedService<DepositScanWorker>();
        services.AddHostedService<SweepWorker>();
        services.AddHostedService<AbpAdmin.Collection.Withdrawals.WithdrawBroadcastWorker>();
        services.AddHostedService<HotWalletWatchWorker>();
        return services;
    }
}
