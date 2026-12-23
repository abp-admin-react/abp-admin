using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Extensions.Logging;
using System.Threading.Tasks;
using AbpAdmin.Collection.Chain;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Collection.Localization;
using AbpAdmin.Collection.Permissions;
using AbpAdmin.Collection.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Security.Encryption;
using Volo.Abp.Settings;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;
using Volo.Abp.Validation;

namespace AbpAdmin.Collection.Services;

public class AddNetworkApiKeyInput
{
    public Guid NetworkId { get; set; }
    public string Provider { get; set; } = default!;
    public string Key { get; set; } = default!;
    public string? Label { get; set; }
}

public class ConfigureNetworkInput
{
    private int? _estimatedArrivalMinutes;
    private int? _nodeLogResultCap;

    public Guid NetworkId { get; set; }
    public string? RpcUrl { get; set; }
    public int? NodeLogResultCap
    {
        get => _nodeLogResultCap;
        set
        {
            _nodeLogResultCap = value;
            HasNodeLogResultCap = true;
        }
    }

    internal bool HasNodeLogResultCap { get; private set; }

    public string DepositFeeRate { get; set; } = default!;
    public string AutoCreditMaxAmount { get; set; } = default!;

    public int? EstimatedArrivalMinutes
    {
        get => _estimatedArrivalMinutes;
        set
        {
            _estimatedArrivalMinutes = value;
            HasEstimatedArrivalMinutes = true;
        }
    }

    internal bool HasEstimatedArrivalMinutes { get; private set; }
}

public class ConfigureTransactionRpcInput
{
    public Guid NetworkId { get; set; }
    public string? RpcUrl { get; set; }
    public bool ClearRpcUrl { get; set; }
}

public record TransactionRpcDto(string? RpcUrlMasked);

public class ConfigureAnkrInput
{
    private string? _group;

    public Guid NetworkId { get; set; }
    public string? PlatformAuthKey { get; set; }
    public bool ClearPlatformAuthKey { get; set; }
    public int? ScanIntervalSeconds { get; set; }

    public string? Group
    {
        get => _group;
        set
        {
            _group = value;
            HasGroup = true;
        }
    }

    internal bool HasGroup { get; private set; }
}

public record AnkrSettingsDto(string? PlatformAuthKeyMasked, string? Group, int ScanIntervalSeconds);

public record AnkrBalanceDto(string Status, string? Credits, string? BalanceUsd, DateTime? CheckedAt);

public class TestNodeCredentialInput
{
    private string? _group;

    public Guid NetworkId { get; set; }
    public string Provider { get; set; } = default!;
    public string? Key { get; set; }
    public Guid? KeyId { get; set; }
    public string? Group
    {
        get => _group;
        set
        {
            _group = value;
            HasGroup = true;
        }
    }

    internal bool HasGroup { get; private set; }
}

public record TestNodeCredentialDto(bool Passed, string Message, string? Credits = null, string? BalanceUsd = null);

public class ConfigureNetworkTokenInput
{
    public Guid NetworkId { get; set; }
    public Guid TokenId { get; set; }
    public string MinDeposit { get; set; } = default!;
    public bool IsEnabled { get; set; }
}

public class NetworkStatusDto
{
    public Guid Id { get; set; }
    public string Network { get; set; } = default!;
    public long ChainId { get; set; }
    public bool HasMnemonic { get; set; }
    public string? RpcUrlMasked { get; set; }
    public int? NodeLogResultCap { get; set; }
    public long? LatestChainHead { get; set; }
    public DateTime? ScanHeartbeatAt { get; set; }
    public DateTime? SweepHeartbeatAt { get; set; }
    public DateTime? ScanBehindAlertedAt { get; set; }
    public DateTime? SweepStuckAlertedAt { get; set; }
    public DateTime? GasLowAlertedAt { get; set; }
    public bool ScanEnabled { get; set; }
    public bool SweepEnabled { get; set; }

    public bool HotWalletWatchEnabled { get; set; }

    public int HeldDepositCount { get; set; }

    public string HeldDepositTotal { get; set; } = default!;

    public decimal DepositFeeRate { get; set; }

    public int? EstimatedArrivalMinutes { get; set; }

    public string AutoCreditMaxAmount { get; set; } = default!;

    public List<TokenStatusDto> Tokens { get; set; } = new();
}

public class TokenStatusDto
{
    public Guid Id { get; set; }
    public string Symbol { get; set; } = default!;
    public string ContractAddress { get; set; } = default!;
    public string MinDeposit { get; set; } = default!;
    public string? VaultAddress { get; set; }
    public long? LastScannedBlock { get; set; }
    public DateTime? LastScanAt { get; set; }
    public string? LastScanProvider { get; set; }
    public DateTime? LastScanProviderAt { get; set; }
    public string? LastScanFailure { get; set; }
    public long? ScanReplayFromBlock { get; set; }
    public bool IsEnabled { get; set; }
    public long? BlocksBehind { get; set; }
}

public class DepositOrderListDto
{
    public Guid Id { get; set; }
    public string TxHash { get; set; } = default!;
    public int LogIndex { get; set; }
    public Guid UserId { get; set; }
    public string? UserDisplayName { get; set; }
    public string ToAddress { get; set; } = default!;
    public string FromAddress { get; set; } = default!;
    public string? Amount { get; set; }

    public string? Fee { get; set; }

    public string? ActualAmount { get; set; }
    public string RawAmount { get; set; } = default!;
    public string Symbol { get; set; } = default!;
    public string NetworkName { get; set; } = default!;
    public long BlockNumber { get; set; }
    public string Status { get; set; } = default!;
    public Guid? SweepTaskId { get; set; }
    public Guid? BalanceTxnId { get; set; }
    public bool ManuallyReleased { get; set; }
    public DateTime CreationTime { get; set; }
}

public class SweepTaskListDto
{
    public Guid Id { get; set; }
    public string Symbol { get; set; } = default!;
    public Guid UserId { get; set; }
    public string Address { get; set; } = default!;
    public int AddressIndex { get; set; }
    public string Amount { get; set; } = default!;
    public string Status { get; set; } = default!;
    public bool Retryable { get; set; }
    public string? FailReason { get; set; }
    public string? TxHash { get; set; }
    public long? NonceUsed { get; set; }
    public string? GasTxHash { get; set; }
    public DateTime StatusChangedAt { get; set; }
    public DateTime CreationTime { get; set; }
}

public class VaultCheckListDto : VaultCheckLatestDto
{
    public Guid Id { get; set; }
}

public class ChainApiKeyDto
{
    public Guid Id { get; set; }
    public string Provider { get; set; } = default!;
    public string? Label { get; set; }
    public string MaskedKey { get; set; } = default!;
    public bool IsEnabled { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public int ConsecutiveFailures { get; set; }
    public DateTime CreationTime { get; set; }
}

public class ChainApiKeysDto
{
    public List<ChainApiKeyDto> RpcKeys { get; set; } = new();
    public List<ChainApiKeyDto> EtherscanKeys { get; set; } = new();
    public string? RpcFallbackMasked { get; set; }
    public bool EtherscanFallbackPresent { get; set; }
}

[Authorize]
public partial class CollectionNetworkAdminAppService : ApplicationService
{
    private readonly IDbContextProvider<CollectionDbContext> _dbContextProvider;
    private readonly IStringEncryptionService _encryptor;
    private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;
    private readonly IAbpDistributedLock _distributedLock;
    private readonly Volo.Abp.SettingManagement.ISettingManager _settingManager;
    private readonly IRepository<IdentityUser, Guid> _users;
    private readonly ChainKeyProvider _chainKeys;
    private readonly ChainRuntimeSettings _runtimeSettings;
    private readonly AnkrPlatformBalanceClient _ankrBalanceClient;
    private readonly ChainProviderProbe _providerProbe;

    public CollectionNetworkAdminAppService(
        IDbContextProvider<CollectionDbContext> dbContextProvider,
        IStringEncryptionService encryptor,
        Microsoft.Extensions.Configuration.IConfiguration configuration,
        IAbpDistributedLock distributedLock,
        Volo.Abp.SettingManagement.ISettingManager settingManager,
        IRepository<IdentityUser, Guid> users,
        ChainKeyProvider chainKeys,
        ChainRuntimeSettings runtimeSettings,
        AnkrPlatformBalanceClient ankrBalanceClient,
        ChainProviderProbe providerProbe)
    {
        _dbContextProvider = dbContextProvider;
        _encryptor = encryptor;
        _configuration = configuration;
        _distributedLock = distributedLock;
        _settingManager = settingManager;
        _users = users;
        _chainKeys = chainKeys;
        _runtimeSettings = runtimeSettings;
        _ankrBalanceClient = ankrBalanceClient;
        _providerProbe = providerProbe;
        LocalizationResource = typeof(CollectionResource);
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    [HttpGet("api/app/collection-network-admin/runtime-settings")]
    public virtual async Task<ChainRuntimeSettingsDto> GetRuntimeSettingsAsync()
    {
        CurrentTenant.AssertHost();
        var result = await _runtimeSettings.ReadAsync()
            ?? CollectionChainWorkerOptions.FromConfiguration(_configuration).ToRuntimeSettings();
        result.HasEncryptionKey = !string.IsNullOrWhiteSpace(await _chainKeys.GetAsync());
        return result;
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    [HttpPut("api/app/collection-network-admin/runtime-settings")]
    public virtual async Task<ChainRuntimeSettingsDto> UpdateRuntimeSettingsAsync([FromBody] ChainRuntimeSettingsDto input)
    {
        CurrentTenant.AssertHost();
        var recipients = input.AlertRecipientUserIds;
        if (!ChainRuntimeSettings.IsValidBudget(input.ChainRoundBudgetSeconds)
            || !ChainRuntimeSettings.IsValidBudget(input.WithdrawRoundBudgetSeconds)
            || recipients == null || recipients.Length > ChainRuntimeSettings.MaxRecipients
            || recipients.Contains(Guid.Empty))
        {
            throw new BusinessException(CollectionErrorCodes.InvalidChainRuntimeSettings);
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var uniqueRecipients = recipients.Distinct().ToArray();
        if (uniqueRecipients.Length > 0)
        {
            var users = await _users.GetQueryableAsync();
            var activeHostCount = await users.CountAsync(user =>
                uniqueRecipients.Contains(user.Id) && user.TenantId == null && user.IsActive);
            if (activeHostCount != uniqueRecipients.Length)
            {
                throw new BusinessException(CollectionErrorCodes.InvalidChainRuntimeSettings);
            }
        }

        var settings = new ChainRuntimeSettingsDto
        {
            ChainRoundBudgetSeconds = input.ChainRoundBudgetSeconds,
            WithdrawRoundBudgetSeconds = input.WithdrawRoundBudgetSeconds,
            AlertRecipientUserIds = uniqueRecipients,
            UseLegacyExplorerFallback = input.UseLegacyExplorerFallback,
        };
        var db = await _dbContextProvider.GetDbContextAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('Collection:RuntimeSettings'))");
        var hasEncryptionKey = !string.IsNullOrWhiteSpace(await _chainKeys.GetAsync());
        await _settingManager.SetGlobalAsync(CollectionSettings.Chain.Runtime, JsonSerializer.Serialize(settings));
        await uow.CompleteAsync();
        settings.HasEncryptionKey = hasEncryptionKey;
        return settings;
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    [DisableAuditing]
    [HttpPost("api/app/collection-network-admin/initialize-encryption")]
    public virtual async Task InitializeEncryptionAsync()
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var db = await _dbContextProvider.GetDbContextAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('Collection:InitializeEncryption'))");
        if (!string.IsNullOrWhiteSpace(await _chainKeys.GetAsync()))
        {
            await uow.CompleteAsync();
            return;
        }

        if (await db.Networks.AnyAsync(network => network.RpcCipher != null || network.MnemonicCipher != null
                || network.WithdrawVaultKeyCipher != null || network.AnkrPlatformAuthKeyCipher != null
                || network.LegacyDepositRpcCipher != null)
            || await db.ChainApiKeys.AnyAsync() || await db.ScanProviders.AnyAsync())
        {
            throw new BusinessException(CollectionErrorCodes.MasterKeyMissing);
        }

        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await _settingManager.SetGlobalAsync(CollectionSettings.Chain.MasterKey, key);
        await uow.CompleteAsync();
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task<List<CollectionNetworkSummaryDto>> GetNetworksAsync()
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var result = await CollectionNetworkQueries.ListAsync(await _dbContextProvider.GetDbContextAsync());
        await uow.CompleteAsync();
        return result;
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task<NetworkStatusDto> GetStatusAsync(Guid? networkId = null)
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var network = networkId.HasValue
            ? await dbContext.Networks.FirstOrDefaultAsync(n => n.Id == networkId.Value)
            : await dbContext.Networks.OrderBy(n => n.CreationTime).FirstOrDefaultAsync();
        if (network == null)
        {
            throw new BusinessException(CollectionErrorCodes.DepositNotOpen);
        }

        var tokens = await dbContext.Tokens
            .Where(t => t.NetworkId == network.Id)
            .OrderBy(t => t.Symbol)
            .ToListAsync();
        var head = network.LatestChainHead ?? 0;

        var held = await dbContext.DepositOrders.AsNoTracking()
            .Where(o => o.NetworkId == network.Id && o.Status == DepositOrderStatus.Confirmed
                        && o.SweepTaskId == null && !o.ManuallyReleased)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Total = g.Sum(o => o.Amount ?? 0m) })
            .FirstOrDefaultAsync();
        await uow.CompleteAsync();

        return new NetworkStatusDto
        {
            Id = network.Id,
            HeldDepositCount = held?.Count ?? 0,
            HeldDepositTotal = CollectionAmounts.Format(held?.Total ?? 0m),
            Network = network.Name,
            ChainId = network.ChainId,
            HasMnemonic = !string.IsNullOrEmpty(network.MnemonicCipher),
            RpcUrlMasked = await MaskUrlAsync(network.RpcCipher),
            NodeLogResultCap = network.NodeLogResultCap,
            LatestChainHead = network.LatestChainHead,
            ScanHeartbeatAt = network.ScanHeartbeatAt,
            SweepHeartbeatAt = network.SweepHeartbeatAt,
            ScanBehindAlertedAt = network.ScanBehindAlertedAt,
            SweepStuckAlertedAt = network.SweepStuckAlertedAt,
            GasLowAlertedAt = network.GasLowAlertedAt,
            ScanEnabled = await SettingProvider.IsTrueAsync(CollectionSettings.Chain.ScanEnabled),
            SweepEnabled = await SettingProvider.IsTrueAsync(CollectionSettings.Chain.SweepEnabled),
            HotWalletWatchEnabled = await SettingProvider.IsTrueAsync(CollectionSettings.Chain.HotWalletWatchEnabled),
            DepositFeeRate = network.DepositFeeRate,
            EstimatedArrivalMinutes = network.GetEstimatedArrivalMinutes(),
            AutoCreditMaxAmount = Contracts.CollectionAmounts.Format(network.AutoCreditMaxAmount),
            Tokens = tokens.Select(t => new TokenStatusDto
            {
                Id = t.Id,
                Symbol = t.Symbol,
                ContractAddress = t.ContractAddress,
                MinDeposit = t.MinDeposit,
                VaultAddress = t.VaultAddress,
                LastScannedBlock = t.LastScannedBlock,
                LastScanAt = t.LastScanAt,
                LastScanProvider = t.LastScanProvider,
                LastScanProviderAt = t.LastScanProviderAt,
                LastScanFailure = t.LastScanFailure,
                ScanReplayFromBlock = t.ScanReplayFromBlock,
                IsEnabled = t.IsEnabled,
                BlocksBehind = t.LastScannedBlock.HasValue && head > 0 ? head - t.LastScannedBlock.Value : null,
            }).ToList(),
        };
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task SetChainSwitchesAsync(
        bool? scanEnabled = null, bool? sweepEnabled = null, bool? hotWalletWatchEnabled = null)
    {
        CurrentTenant.AssertHost();
        if (scanEnabled == null && sweepEnabled == null && hotWalletWatchEnabled == null)
        {
            return;
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var settingManager = _settingManager;
        if (scanEnabled.HasValue)
        {
            await settingManager.SetGlobalAsync(CollectionSettings.Chain.ScanEnabled, scanEnabled.Value ? "true" : "false");
        }
        if (sweepEnabled.HasValue)
        {
            await settingManager.SetGlobalAsync(CollectionSettings.Chain.SweepEnabled, sweepEnabled.Value ? "true" : "false");
        }
        if (hotWalletWatchEnabled.HasValue)
        {
            await settingManager.SetGlobalAsync(
                CollectionSettings.Chain.HotWalletWatchEnabled, hotWalletWatchEnabled.Value ? "true" : "false");
        }

        await uow.CompleteAsync();
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task ApproveLargeDepositAsync(Guid id)
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var db = await _dbContextProvider.GetDbContextAsync();
        var addressId = await db.DepositOrders.AsNoTracking().Where(o => o.Id == id)
            .Select(o => (Guid?)o.AddressId).SingleOrDefaultAsync();
        if (addressId == null)
        {
            throw new BusinessException(CollectionErrorCodes.CollectionNotFound).WithData("DepositOrderId", id);
        }

        await DepositSweepQueue.LockAddressAsync(db, addressId.Value);
        var order = await db.DepositOrders.SingleAsync(o => o.Id == id);
        if (order.SweepTaskId != null
            && order.Status is DepositOrderStatus.Confirmed or DepositOrderStatus.Sweeping or DepositOrderStatus.Swept)
        {
            if (order.Status == DepositOrderStatus.Confirmed)
            {
                order.ManuallyReleased = true;
            }
            await uow.CompleteAsync();
            return;
        }

        if (order.Status != DepositOrderStatus.Confirmed)
        {
            throw new BusinessException(CollectionErrorCodes.DepositNotReleasable)
                .WithData("Reason", $"当前状态 {order.Status} 不可放行");
        }

        order.ManuallyReleased = true;
        await DepositSweepQueue.EnqueueAsync(db, new[] { order }, () => GuidGenerator.Create(), Clock.Now);
        await uow.CompleteAsync();
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task RetrySweepTaskAsync(Guid id)
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var task = await dbContext.SweepTasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (task == null)
        {
            throw new BusinessException(CollectionErrorCodes.SweepTaskNotFound).WithData("SweepTaskId", id);
        }

        if (task.Status != SweepTaskStatus.Failed)
        {
            throw new BusinessException(CollectionErrorCodes.SweepTaskNotRetryable)
                .WithData("Reason", $"仅 Failed 任务可重试（当前 {task.Status}）");
        }

        var now = Clock.Now;
        var rows = await dbContext.SweepTasks
            .Where(t => t.Id == id && t.Status == SweepTaskStatus.Failed)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.Status, SweepTaskStatus.Queued)
                .SetProperty(t => t.Retryable, false)
                .SetProperty(t => t.FailReason, (string?)null)
                .SetProperty(t => t.StatusChangedAt, now));
        if (rows == 0)
        {
            Logger.LogDebug("归集任务 {SweepTaskId} 状态已变化，本次未重新排队", id);
        }

        await uow.CompleteAsync();
        if (rows != 0)
        {
            Logger.LogInformation("归集任务 {SweepTaskId} 已手动重新排队，原失败原因：{FailReason}",
                id, task.FailReason);
        }
    }

    public virtual Task<PagedResultDto<DepositOrderListDto>> GetDepositOrdersAsync(
        int skipCount, int maxResultCount, string? status = null, string? symbol = null,
        Guid? depositId = null, Guid? sweepTaskId = null, CancellationToken cancellationToken = default) =>
        ReadDepositOrdersPageAsync(null, skipCount, maxResultCount, status, symbol, depositId, sweepTaskId, cancellationToken);

    [HttpPost("api/app/collection-network-admin/deposit-orders/query")]
    public virtual Task<PagedResultDto<DepositOrderListDto>> QueryDepositOrdersAsync(
        [FromBody] GridQueryInput grid, [FromQuery] string? status = null, [FromQuery] string? symbol = null,
        [FromQuery] Guid? depositId = null, [FromQuery] Guid? sweepTaskId = null, CancellationToken cancellationToken = default) =>
        ReadDepositOrdersPageAsync(grid, grid.SkipCount, grid.MaxResultCount, status, symbol, depositId, sweepTaskId, cancellationToken);

    private async Task<PagedResultDto<DepositOrderListDto>> ReadDepositOrdersPageAsync(GridQueryInput? grid,
        int skipCount, int maxResultCount, string? status, string? symbol,
        Guid? depositId, Guid? sweepTaskId, CancellationToken cancellationToken)
    {
        await CheckOperationsReadAccessAsync();
        if (maxResultCount <= 0 || maxResultCount > 200) maxResultCount = 20;
        using var uow = UnitOfWorkManager.Begin(new AbpUnitOfWorkOptions
        {
            IsTransactional = true,
            IsolationLevel = System.Data.IsolationLevel.RepeatableRead,
        }, requiresNew: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var query = dbContext.DepositOrders.AsNoTracking();

        if (depositId is { } id)
        {
            query = query.Where(o => o.Id == id);
        }
        if (sweepTaskId is { } sweepId)
        {
            query = query.Where(o => o.SweepTaskId == sweepId);
        }

        if (ParseStatus<DepositOrderStatus>(status) is { } depositStatus)
        {
            query = query.Where(o => o.Status == depositStatus);
        }
        if (!string.IsNullOrEmpty(symbol))
        {
            var tokenSymbol = symbol.ToUpperInvariant();
            query = query.Where(o => dbContext.Tokens.Any(t => t.Id == o.TokenId && t.Symbol.ToUpper() == tokenSymbol));
        }

        var definition = new GridQueryDefinition<ColDepositOrder>()
            .SearchableField("id", x => x.Id.ToString())
            .SearchableField("txHash", x => x.TxHash)
            .Field("logIndex", x => x.LogIndex)
            .SearchableField("userId", x => x.UserId.ToString())
            .SearchableField("symbol", x => dbContext.Tokens.Where(t => t.Id == x.TokenId).Select(t => t.Symbol).FirstOrDefault() ?? "?")
            .SearchableField("networkName", x => dbContext.Networks.Where(n => n.Id == x.NetworkId).Select(n => n.Name).FirstOrDefault() ?? "?")
            .Field("amount", x => x.Amount)
            .Field("fee", x => x.Fee)
            .Field("actualAmount", x => x.ActualAmount ?? x.Amount)
            .SearchableEnumField("status", x => x.Status)
            .Field("blockNumber", x => x.BlockNumber)
            .SearchableField("toAddress", x => x.ToAddress)
            .SearchableField("fromAddress", x => x.FromAddress)
            .Field("creationTime", x => x.CreationTime);
        if (grid != null) query = definition.Filter(query, grid);
        var total = await query.LongCountAsync(cancellationToken);
        var items = await (grid == null
            ? query.OrderByDescending(o => o.CreationTime).ThenBy(o => o.Id)
            : definition.OrderBy(query, grid, "creationTime", true, x => x.Id))
            .Skip(Math.Max(0, skipCount))
            .Take(maxResultCount)
            .Select(o => new DepositOrderListDto
            {
                Id = o.Id,
                TxHash = o.TxHash,
                LogIndex = o.LogIndex,
                UserId = o.UserId,
                ToAddress = o.ToAddress,
                FromAddress = o.FromAddress,
                Amount = o.Amount == null ? null : CollectionAmounts.Format(o.Amount.Value),
                Fee = o.Fee == null ? null : CollectionAmounts.Format(o.Fee.Value),
                ActualAmount = o.ActualAmount == null ? null : CollectionAmounts.Format(o.ActualAmount.Value),
                RawAmount = o.RawAmount,
                Symbol = dbContext.Tokens.Where(t => t.Id == o.TokenId).Select(t => t.Symbol).FirstOrDefault() ?? "?",
                NetworkName = dbContext.Networks.Where(n => n.Id == o.NetworkId).Select(n => n.Name).FirstOrDefault() ?? "?",
                BlockNumber = o.BlockNumber,
                Status = o.Status.ToString(),
                SweepTaskId = o.SweepTaskId,
                ManuallyReleased = o.ManuallyReleased,
                CreationTime = o.CreationTime,
            }).ToListAsync(cancellationToken);

        if (items.Count > 0)
        {
            var creditKeys = items.Select(o => BalanceIdempotencyKeys.ForDepositOrder(o.Id)).ToList();
            var credits = await dbContext.BalanceTxns.AsNoTracking()
                .Where(t => t.Action == BalanceActions.DepositCredit && creditKeys.Contains(t.IdempotencyKey))
                .Select(t => new { t.Id, t.UserId, t.IdempotencyKey })
                .ToDictionaryAsync(t => t.IdempotencyKey, cancellationToken);
            foreach (var item in items)
            {
                if (credits.TryGetValue(BalanceIdempotencyKeys.ForDepositOrder(item.Id), out var credit) && credit.UserId == item.UserId)
                {
                    item.BalanceTxnId = credit.Id;
                }
            }
        }
        var names = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>()
            .UserDisplayNamesAsync(items.Select(x => (Guid?)x.UserId), cancellationToken);
        foreach (var item in items)
        {
            item.UserDisplayName = names.GetValueOrDefault(item.UserId);
        }
        await uow.CompleteAsync(cancellationToken);
        return new PagedResultDto<DepositOrderListDto>(total, items);
    }

    public virtual Task<PagedResultDto<SweepTaskListDto>> GetSweepTasksAsync(
        int skipCount, int maxResultCount, string? status = null, Guid? sweepTaskId = null, CancellationToken cancellationToken = default) =>
        ReadSweepTasksPageAsync(null, skipCount, maxResultCount, status, sweepTaskId, cancellationToken);

    [HttpPost("api/app/collection-network-admin/sweep-tasks/query")]
    public virtual Task<PagedResultDto<SweepTaskListDto>> QuerySweepTasksAsync(
        [FromBody] GridQueryInput grid, [FromQuery] string? status = null, [FromQuery] Guid? sweepTaskId = null,
        CancellationToken cancellationToken = default) =>
        ReadSweepTasksPageAsync(grid, grid.SkipCount, grid.MaxResultCount, status, sweepTaskId, cancellationToken);

    private async Task<PagedResultDto<SweepTaskListDto>> ReadSweepTasksPageAsync(GridQueryInput? grid,
        int skipCount, int maxResultCount, string? status, Guid? sweepTaskId, CancellationToken cancellationToken)
    {
        await CheckOperationsReadAccessAsync();
        if (maxResultCount <= 0 || maxResultCount > 200) maxResultCount = 20;
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var query = dbContext.SweepTasks.AsNoTracking();
        if (sweepTaskId is { } id)
        {
            query = query.Where(t => t.Id == id);
        }

        if (ParseStatus<SweepTaskStatus>(status) is { } sweepStatus)
        {
            query = query.Where(t => t.Status == sweepStatus);
        }

        var definition = new GridQueryDefinition<ColSweepTask>()
            .SearchableField("id", x => x.Id.ToString())
            .SearchableField("userId", x => x.UserId.ToString())
            .SearchableField("symbol", x => dbContext.Tokens.Where(t => t.Id == x.TokenId).Select(t => t.Symbol).FirstOrDefault() ?? "?")
            .Field("amount", x => x.Amount)
            .SearchableEnumField("status", x => x.Status)
            .SearchableField("address", x => x.Address)
            .Field("addressIndex", x => x.AddressIndex)
            .SearchableField("txHash", x => x.TxHash)
            .Field("nonceUsed", x => x.NonceUsed)
            .Field("retryable", x => x.Retryable)
            .SearchableField("failReason", x => x.FailReason)
            .Field("statusChangedAt", x => x.StatusChangedAt)
            .Field("creationTime", x => x.CreationTime);
        if (grid != null) query = definition.Filter(query, grid);
        var total = await query.LongCountAsync(cancellationToken);
        var items = await (grid == null
            ? query.OrderByDescending(t => t.CreationTime).ThenBy(t => t.Id)
            : definition.OrderBy(query, grid, "creationTime", true, x => x.Id))
            .Skip(Math.Max(0, skipCount))
            .Take(maxResultCount)
            .Select(t => new SweepTaskListDto
            {
                Id = t.Id,
                Symbol = dbContext.Tokens.Where(token => token.Id == t.TokenId).Select(token => token.Symbol).FirstOrDefault() ?? "?",
                UserId = t.UserId,
                Address = t.Address,
                AddressIndex = t.AddressIndex,
                Amount = CollectionAmounts.Format(t.Amount),
                Status = t.Status.ToString(),
                Retryable = t.Retryable,
                FailReason = t.FailReason,
                TxHash = t.TxHash,
                NonceUsed = t.NonceUsed,
                GasTxHash = t.GasTxHash,
                StatusChangedAt = t.StatusChangedAt,
                CreationTime = t.CreationTime,
            }).ToListAsync(cancellationToken);
        await uow.CompleteAsync(cancellationToken);
        return new PagedResultDto<SweepTaskListDto>(total, items);
    }

    public virtual Task<PagedResultDto<VaultCheckListDto>> GetVaultChecksAsync(
        int skipCount, int maxResultCount, CancellationToken cancellationToken = default) =>
        ReadVaultChecksPageAsync(null, skipCount, maxResultCount, cancellationToken);

    [HttpPost("api/app/collection-network-admin/vault-checks/query")]
    public virtual Task<PagedResultDto<VaultCheckListDto>> QueryVaultChecksAsync([FromBody] GridQueryInput grid, CancellationToken cancellationToken = default) =>
        ReadVaultChecksPageAsync(grid, grid.SkipCount, grid.MaxResultCount, cancellationToken);

    private async Task<PagedResultDto<VaultCheckListDto>> ReadVaultChecksPageAsync(GridQueryInput? grid,
        int skipCount, int maxResultCount, CancellationToken cancellationToken)
    {
        await CheckOperationsReadAccessAsync();
        if (maxResultCount <= 0 || maxResultCount > 200) maxResultCount = 20;
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var query = dbContext.VaultChecks.AsNoTracking();

        var definition = new GridQueryDefinition<ColVaultCheck>()
            .SearchableField("symbol", x => x.Symbol)
            .SearchableField("status", x => x.ReconciliationStatus == VaultReconciliationStatus.Balanced ? "平衡"
                : x.ReconciliationStatus == VaultReconciliationStatus.Surplus ? "盈余"
                : x.ReconciliationStatus == VaultReconciliationStatus.TimingDifference ? "记账时差"
                : x.ReconciliationStatus == VaultReconciliationStatus.Shortfall ? "缺口"
                : x.ReconciliationStatus == VaultReconciliationStatus.Inconclusive ? "待核实" : "历史记录")
            .SearchableEnumField("reconciliationStatus", x => x.ReconciliationStatus)
            .Field("vaultBalance", x => x.VaultBalance)
            .Field("userTotal", x => x.UserTotal)
            .Field("difference", x => x.Difference)
            .Field("referenceBlock", x => x.ReferenceBlock)
            .SearchableField("referenceVaultAddress", x => x.ReferenceVaultAddress ?? "")
            .Field("pendingCredit", x => x.PendingCredit)
            .Field("postedAfterBlock", x => x.PostedAfterBlock)
            .Field("reconciledDifference", x => x.ReconciledDifference)
            .Field("checkedAt", x => x.CheckedAt);
        if (grid != null) query = definition.Filter(query, grid);
        var total = await query.LongCountAsync(cancellationToken);
        var items = await (grid == null
            ? query.OrderByDescending(v => v.CheckedAt).ThenBy(v => v.Id)
            : definition.OrderBy(query, grid, "checkedAt", true, x => x.Id))
            .Skip(Math.Max(0, skipCount))
            .Take(maxResultCount)
            .Select(v => new VaultCheckListDto
            {
                Id = v.Id,
                Symbol = v.Symbol,
                VaultBalance = CollectionAmounts.Format(v.VaultBalance),
                UserTotal = CollectionAmounts.Format(v.UserTotal),
                Difference = CollectionAmounts.Format(v.Difference),
                ReconciliationStatus = v.ReconciliationStatus.ToString(),
                ReferenceBlock = v.ReferenceBlock,
                ReferenceVaultAddress = v.ReferenceVaultAddress,
                PendingCredit = CollectionAmounts.FormatNullable(v.PendingCredit),
                PostedAfterBlock = CollectionAmounts.FormatNullable(v.PostedAfterBlock),
                ReconciledDifference = CollectionAmounts.FormatNullable(v.ReconciledDifference),
                CheckedAt = v.CheckedAt,
            }).ToListAsync(cancellationToken);
        await uow.CompleteAsync(cancellationToken);
        return new PagedResultDto<VaultCheckListDto>(total, items);
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    [HttpGet("api/app/collection-network-admin/ankr-settings")]
    public virtual async Task<AnkrSettingsDto> GetAnkrSettingsAsync(Guid? networkId = null)
    {
        CurrentTenant.AssertHost();
        var db = await _dbContextProvider.GetDbContextAsync();
        var network = await RequireAnkrNetworkAsync(db, networkId);
        var interval = await SettingProvider.GetScanIntervalSecondsAsync();
        var masked = network.AnkrPlatformAuthKeyCipher != null
            ? MaskApiKey(await ReadProviderKeyAsync(network.AnkrPlatformAuthKeyCipher))
            : null;
        return new AnkrSettingsDto(masked, network.AnkrGroup, interval);
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    [DisableAuditing]
    [HttpPost("api/app/collection-network-admin/configure-ankr")]
    public virtual async Task ConfigureAnkrAsync([FromBody] ConfigureAnkrInput input)
    {
        CurrentTenant.AssertHost();
        var key = string.IsNullOrWhiteSpace(input.PlatformAuthKey) ? null : input.PlatformAuthKey.Trim();
        var group = string.IsNullOrWhiteSpace(input.Group) ? null : input.Group.Trim();
        if ((input.ClearPlatformAuthKey && key != null) || !IsValidPlatformKey(key) || !IsValidAnkrGroup(group)
            || input.ScanIntervalSeconds is < ChainDefaults.MinIntervalSeconds or > ChainDefaults.MaxScanIntervalSeconds)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAnkrSettings);
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var db = await _dbContextProvider.GetDbContextAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('Collection:AnkrSettings'))");
        var network = await RequireAnkrNetworkAsync(db, input.NetworkId);
        if (key != null)
        {
            network.AnkrPlatformAuthKeyCipher = HdKeyService.Protect(key, await RequireMasterKeyAsync(), _encryptor);
        }
        else if (input.ClearPlatformAuthKey)
        {
            network.AnkrPlatformAuthKeyCipher = null;
        }
        if (input.HasGroup)
        {
            network.AnkrGroup = group;
        }
        if (input.ScanIntervalSeconds is int seconds)
        {
            await _settingManager.SetGlobalAsync(CollectionSettings.Chain.ScanIntervalSeconds,
                seconds.ToString(CultureInfo.InvariantCulture));
        }

        await db.SaveChangesAsync();
        await uow.CompleteAsync();
    }

    [HttpGet("api/app/collection-network-admin/ankr-balance")]
    public virtual async Task<AnkrBalanceDto> GetAnkrBalanceAsync(Guid? networkId = null, CancellationToken cancellationToken = default)
    {
        await CheckOperationsReadAccessAsync();
        var db = await _dbContextProvider.GetDbContextAsync();
        var network = await RequireAnkrNetworkAsync(db, networkId);
        if (network.AnkrPlatformAuthKeyCipher == null)
        {
            return new AnkrBalanceDto("notConfigured", null, null, null);
        }

        var key = await ReadProviderKeyAsync(network.AnkrPlatformAuthKeyCipher);
        var result = key == null ? null : await _ankrBalanceClient.ReadAsync(key, network.AnkrGroup, cancellationToken);
        return result is { } balance
            ? new AnkrBalanceDto("available", balance.Credits, balance.BalanceUsd, Clock.Now)
            : new AnkrBalanceDto("unavailable", null, null, Clock.Now);
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    [DisableAuditing]
    [UnitOfWork(isTransactional: false)]
    [HttpPost("api/app/collection-network-admin/test-node-credential")]
    public virtual async Task<TestNodeCredentialDto> TestNodeCredentialAsync(
        [FromBody] TestNodeCredentialInput input, CancellationToken cancellationToken = default)
    {
        CurrentTenant.AssertHost();
        var key = string.IsNullOrWhiteSpace(input.Key) ? null : input.Key.Trim();
        var provider = input.Provider switch
        {
            "RpcBsc" => ChainApiKeyProvider.RpcBsc,
            "EtherscanV2" => ChainApiKeyProvider.EtherscanV2,
            _ => (ChainApiKeyProvider?)null,
        };
        var isPlatform = input.Provider == "AnkrPlatform";
        var group = string.IsNullOrWhiteSpace(input.Group) ? null : input.Group.Trim();
        if (input.NetworkId == Guid.Empty || (!isPlatform && !provider.HasValue) || input.KeyId == Guid.Empty
            || (input.KeyId.HasValue && (isPlatform || key != null))
            || (isPlatform && (!IsValidPlatformKey(key) || !IsValidAnkrGroup(group)))
            || (provider is { } keyProvider && (key == null ? !input.KeyId.HasValue : !IsValidKeyShape(keyProvider, key))))
        {
            return new TestNodeCredentialDto(false, L["NodeProbeInvalidInput"]);
        }

        var db = await _dbContextProvider.GetDbContextAsync();
        var network = await db.Networks.AsNoTracking()
            .Where(n => n.Id == input.NetworkId && n.Name == CollectionConsts.BscNetworkName && n.ChainId == CollectionConsts.BscMainnetChainId)
            .Select(n => new { n.AnkrPlatformAuthKeyCipher, n.AnkrGroup })
            .SingleOrDefaultAsync(cancellationToken);
        if (network == null)
        {
            return new TestNodeCredentialDto(false, L["NodeProbeUnsupportedNetwork"]);
        }

        if (isPlatform)
        {
            group = input.HasGroup ? group : network.AnkrGroup;
            if (key == null)
            {
                key = await ReadProviderKeyAsync(network.AnkrPlatformAuthKeyCipher);
            }
            if (!IsValidPlatformKey(key) || !IsValidAnkrGroup(group))
            {
                return new TestNodeCredentialDto(false, L["NodeProbeInvalidInput"]);
            }
        }
        else if (input.KeyId is { } keyId)
        {
            var cipher = await db.ChainApiKeys.AsNoTracking()
                .Where(k => k.Id == keyId && k.NetworkId == input.NetworkId && k.Provider == provider)
                .Select(k => k.KeyCipher)
                .SingleOrDefaultAsync(cancellationToken);
            key = await ReadProviderKeyAsync(cipher);
            if (key != null && provider is { } savedProvider && !IsValidKeyShape(savedProvider, key))
            {
                key = null;
            }
        }

        if (key == null)
        {
            return new TestNodeCredentialDto(false, L["NodeProbeKeyUnavailable"]);
        }

        if (isPlatform)
        {
            var (status, balance) = await _ankrBalanceClient.TestAsync(key, group, cancellationToken);
            if (balance is { } available)
            {
                return new TestNodeCredentialDto(true, L["NodeProbeAnkrPlatformAvailable"], available.Credits, available.BalanceUsd);
            }

            return new TestNodeCredentialDto(false, status == ProviderCredentialStatus.Invalid
                ? L["NodeProbeAnkrPlatformRejected"] : L["NodeProbeUnavailable"]);
        }

        var result = provider == ChainApiKeyProvider.RpcBsc ? await _providerProbe.TestAnkrRpcAsync(key, cancellationToken)
            : await _providerProbe.TestEtherscanAsync(key, cancellationToken);
        var message = result switch
        {
            ProviderCredentialStatus.Available when provider == ChainApiKeyProvider.RpcBsc => L["NodeProbeAnkrRpcAvailable"],
            ProviderCredentialStatus.Available => L["NodeProbeEtherscanAvailable"],
            ProviderCredentialStatus.PlanRequired => L["NodeProbeEtherscanPlanRequired"],
            ProviderCredentialStatus.Invalid when provider == ChainApiKeyProvider.EtherscanV2 => L["NodeProbeEtherscanRejected"],
            ProviderCredentialStatus.Invalid => L["NodeProbeRejected"],
            _ => L["NodeProbeUnavailable"],
        };
        return new TestNodeCredentialDto(result == ProviderCredentialStatus.Available, message);
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    [HttpGet("api/app/collection-network-admin/transaction-rpc")]
    public virtual async Task<TransactionRpcDto> GetTransactionRpcAsync(Guid networkId)
    {
        CurrentTenant.AssertHost();
        var network = await RequireNetworkAsync(await _dbContextProvider.GetDbContextAsync(), networkId);
        return new TransactionRpcDto(await MaskUrlAsync(network.RpcCipher));
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    [DisableAuditing]
    [HttpPost("api/app/collection-network-admin/transaction-rpc")]
    public virtual async Task<TransactionRpcDto> ConfigureTransactionRpcAsync([FromBody] ConfigureTransactionRpcInput input)
    {
        CurrentTenant.AssertHost();
        var rpcUrl = NormalizeRpcUrl(input.RpcUrl);
        if (input.ClearRpcUrl && rpcUrl != null)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidRpcUrl);
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var db = await _dbContextProvider.GetDbContextAsync();
        var network = await RequireNetworkAsync(db, input.NetworkId);
        if (rpcUrl != null)
        {
            network.RpcCipher = HdKeyService.Protect(rpcUrl, await RequireMasterKeyAsync(), _encryptor);
        }
        else if (input.ClearRpcUrl && !string.IsNullOrEmpty(network.RpcCipher))
        {
            var hasAnkrRpc = await db.ChainApiKeys.AnyAsync(key => key.NetworkId == network.Id
                && key.Provider == ChainApiKeyProvider.RpcBsc && key.IsEnabled);
            if (!hasAnkrRpc)
            {
                throw new BusinessException(CollectionErrorCodes.TransactionRpcRequired);
            }

            network.RpcCipher = null;
        }

        var result = new TransactionRpcDto(await MaskUrlAsync(network.RpcCipher));
        await uow.CompleteAsync();
        return result;
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    [DisableAuditing]
    public virtual async Task ConfigureNetworkAsync(ConfigureNetworkInput input)
    {
        CurrentTenant.AssertHost();
        var fee = CollectionAmounts.Parse(input.DepositFeeRate);
        var maximum = CollectionAmounts.Parse(input.AutoCreditMaxAmount);
        if (fee < 0m || fee > 1m || maximum < 0m || input.NodeLogResultCap is < 100)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount);
        }
        var rpcUrl = NormalizeRpcUrl(input.RpcUrl);

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var db = await _dbContextProvider.GetDbContextAsync();
        var network = await RequireNetworkAsync(db, input.NetworkId);
        if (input.HasEstimatedArrivalMinutes && network.IsBscMainnet)
        {
            if (input.EstimatedArrivalMinutes is < 1 or > CollectionConsts.MaxEstimatedArrivalMinutes)
            {
                throw new BusinessException(CollectionErrorCodes.InvalidEstimatedArrivalMinutes);
            }
            network.EstimatedArrivalMinutes = input.EstimatedArrivalMinutes;
        }
        else if (input.EstimatedArrivalMinutes != null)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidEstimatedArrivalMinutes);
        }
        network.DepositFeeRate = fee;
        network.AutoCreditMaxAmount = maximum;
        if (input.HasNodeLogResultCap)
        {
            network.NodeLogResultCap = input.NodeLogResultCap;
        }
        if (rpcUrl != null)
        {
            network.RpcCipher = HdKeyService.Protect(rpcUrl, await RequireMasterKeyAsync(), _encryptor);
        }
        await db.SaveChangesAsync();
        await uow.CompleteAsync();
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task ConfigureTokenAsync(ConfigureNetworkTokenInput input)
    {
        CurrentTenant.AssertHost();
        var minimum = CollectionAmounts.Parse(input.MinDeposit);
        if (minimum <= 0m)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount);
        }
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var db = await _dbContextProvider.GetDbContextAsync();
        var token = await db.Tokens.FirstOrDefaultAsync(row => row.Id == input.TokenId && row.NetworkId == input.NetworkId)
                    ?? throw new BusinessException(CollectionErrorCodes.DepositNotOpen);
        token.MinDeposit = CollectionAmounts.Format(minimum);
        token.IsEnabled = input.IsEnabled;
        await db.SaveChangesAsync();
        await uow.CompleteAsync();
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    [DisableAuditing]
    public virtual async Task<string> GenerateMnemonicAsync(Guid? networkId = null)
    {
        CurrentTenant.AssertHost();
        await using var mnemonicLock = await _distributedLock.TryAcquireAsync(
            CollectionConsts.MnemonicLockKey, timeout: TimeSpan.FromSeconds(5));
        if (mnemonicLock == null)
        {
            throw new BusinessException(CollectionErrorCodes.TryAgain).WithData("Action", "助记词操作进行中，请稍后重试");
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var network = await RequireNetworkAsync(dbContext, networkId);
        var masterKey = await RequireMasterKeyAsync();

        var hasAddresses = await dbContext.DepositAddresses.AnyAsync(a => a.NetworkId == network.Id);
        var hasActiveSweeps = await dbContext.SweepTasks.AnyAsync(t =>
            t.NetworkId == network.Id
            && (t.Status == SweepTaskStatus.Queued || t.Status == SweepTaskStatus.Fueling || t.Status == SweepTaskStatus.Sweeping));
        if (network.LegacyAddressIndexHighWaterMark.HasValue || hasAddresses || hasActiveSweeps)
        {
            throw new BusinessException(CollectionErrorCodes.MnemonicResetRefused);
        }

        var words = HdKeyService.GenerateMnemonic();
        network.MnemonicCipher = HdKeyService.Protect(words, masterKey, _encryptor);
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
        return words;
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task SetNodeLogResultCapAsync(int cap, Guid? networkId = null)
    {
        CurrentTenant.AssertHost();
        if (cap < 100)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidCap).WithData("Cap", cap);
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var network = await RequireNetworkAsync(dbContext, networkId);
        network.NodeLogResultCap = cap;
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
    }

    /// <summary>历史广播可能缺少地址快照，结清前更换金库会让旧回执按新地址核对。</summary>
    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task SetVaultAddressAsync(string symbol, string vaultAddress, Guid? networkId = null)
    {
        CurrentTenant.AssertHost();
        if (string.IsNullOrWhiteSpace(vaultAddress) || !Regex.IsMatch(vaultAddress, "^0x[0-9a-fA-F]{40}$"))
        {
            throw new BusinessException(CollectionErrorCodes.InvalidVaultAddress).WithData("VaultAddress", vaultAddress);
        }

        await using var sweepLock = await _distributedLock.TryAcquireAsync(
            CollectionConsts.SweepLockKey, timeout: TimeSpan.FromSeconds(5));
        if (sweepLock == null)
        {
            throw new BusinessException(CollectionErrorCodes.TryAgain);
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var token = await RequireTokenAsync(dbContext, symbol, networkId);
        if (!string.Equals(token.VaultAddress, vaultAddress, StringComparison.OrdinalIgnoreCase)
            && await dbContext.SweepTasks.AnyAsync(t => t.TokenId == token.Id
                && t.Status != SweepTaskStatus.Swept && t.BroadcastVaultAddress == null
                && (t.TxHash != null || t.NonceUsed != null || t.BroadcastAt != null)))
        {
            throw new BusinessException(CollectionErrorCodes.VaultHasLegacySweep);
        }
        token.VaultAddress = vaultAddress;
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task SetDepositPolicyAsync(decimal feeRate, decimal autoCreditMaxAmount, Guid? networkId = null)
    {
        CurrentTenant.AssertHost();
        if (feeRate < 0m || feeRate > 1m)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount)
                .WithData("Reason", $"DepositFeeRate 必须在 [0,1]：{feeRate}");
        }

        if (autoCreditMaxAmount < 0m)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount)
                .WithData("Reason", $"AutoCreditMaxAmount 必须 ≥ 0（0=全部等放行）：{autoCreditMaxAmount}");
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var network = await RequireNetworkAsync(dbContext, networkId);
        network.DepositFeeRate = feeRate;
        network.AutoCreditMaxAmount = autoCreditMaxAmount;
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task SetMinDepositAsync(string symbol, string minDeposit, Guid? networkId = null)
    {
        CurrentTenant.AssertHost();
        var parsed = CollectionAmounts.Parse(minDeposit);
        if (parsed <= 0)
        {
            throw new BusinessException(CollectionErrorCodes.InvalidAmount).WithData("MinDeposit", minDeposit);
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var token = await RequireTokenAsync(dbContext, symbol, networkId);
        token.MinDeposit = minDeposit;
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task SetTokenEnabledAsync(string symbol, bool isEnabled, Guid? networkId = null)
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var token = await RequireTokenAsync(dbContext, symbol, networkId);
        token.IsEnabled = isEnabled;
        await dbContext.SaveChangesAsync();
        await uow.CompleteAsync();
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task<ChainApiKeysDto> GetApiKeysAsync(Guid? networkId = null)
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var network = await RequireNetworkAsync(dbContext, networkId);
        var keys = await dbContext.ChainApiKeys.AsNoTracking()
            .Where(k => k.NetworkId == network.Id)
            .OrderBy(k => k.Provider).ThenBy(k => k.CreationTime)
            .ToListAsync();
        await uow.CompleteAsync();

        var masterKey = keys.Count == 0 ? string.Empty : await RequireMasterKeyAsync();
        return new ChainApiKeysDto
        {
            RpcKeys = keys.Where(k => k.Provider == ChainApiKeyProvider.RpcBsc)
                .Select(k => ToApiKeyDto(k, masterKey)).ToList(),
            EtherscanKeys = keys.Where(k => k.Provider == ChainApiKeyProvider.EtherscanV2)
                .Select(k => ToApiKeyDto(k, masterKey)).ToList(),
            RpcFallbackMasked = await MaskUrlAsync(network.RpcCipher),
            EtherscanFallbackPresent = !string.IsNullOrEmpty(_configuration[CollectionSettings.Host.EtherscanV2Endpoint])
                && (await _runtimeSettings.ReadAsync())?.UseLegacyExplorerFallback != false,
        };
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    [DisableAuditing]
    [HttpPost("api/app/collection-network-admin/add-api-key")]
    public virtual async Task<ChainApiKeyDto> AddApiKeyFromBodyAsync([FromBody] AddNetworkApiKeyInput input)
    {
        CurrentTenant.AssertHost();
        var provider = input.Provider;
        var key = input.Key;
        var label = input.Label;
        if (!Enum.TryParse<ChainApiKeyProvider>(provider, true, out var providerType))
        {
            throw new BusinessException(CollectionErrorCodes.InvalidApiKey).WithData("Provider", provider);
        }

        var trimmed = key?.Trim() ?? string.Empty;
        if (!IsValidKeyShape(providerType, trimmed))
        {
            throw new BusinessException(CollectionErrorCodes.InvalidApiKey)
                .WithData("Provider", provider)
                .WithData("KeyLength", trimmed.Length);
        }

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var network = await RequireNetworkAsync(dbContext, input.NetworkId);

        var keyHash = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(trimmed))).ToLowerInvariant();
        var duplicate = await dbContext.ChainApiKeys.AnyAsync(k =>
            k.NetworkId == network.Id && k.Provider == providerType && k.KeyHash == keyHash);
        if (duplicate)
        {
            throw new BusinessException(CollectionErrorCodes.ApiKeyExists).WithData("Provider", provider);
        }

        var masterKey = await RequireMasterKeyAsync();
        var row = new ColChainApiKey(GuidGenerator.Create())
        {
            NetworkId = network.Id,
            Provider = providerType,
            Label = string.IsNullOrWhiteSpace(label) ? null : label.Trim(),
            KeyHash = keyHash,
            KeyCipher = '\u0001' + _encryptor.Encrypt(trimmed, masterKey),
            IsEnabled = true,
            CreationTime = Clock.Now,
        };
        await dbContext.ChainApiKeys.AddAsync(row);
        try
        {
            await dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("IX_ColChainApiKeys_NetworkId_Provider_KeyHash") == true)
        {
            throw new BusinessException(CollectionErrorCodes.ApiKeyExists).WithData("Provider", provider);
        }

        await uow.CompleteAsync();

        return ToApiKeyDto(row, masterKey);
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task RemoveApiKeyAsync(Guid id, Guid? networkId = null)
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        await dbContext.ChainApiKeys.Where(k => k.Id == id && (!networkId.HasValue || k.NetworkId == networkId))
            .ExecuteDeleteAsync();
        await uow.CompleteAsync();
    }

    [Authorize(CollectionPermissions.Network.Admin)]
    public virtual async Task SetApiKeyEnabledAsync(Guid id, bool isEnabled, Guid? networkId = null)
    {
        CurrentTenant.AssertHost();
        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        await dbContext.ChainApiKeys
            .Where(k => k.Id == id && (!networkId.HasValue || k.NetworkId == networkId))
            .ExecuteUpdateAsync(s => s.SetProperty(k => k.IsEnabled, isEnabled));
        await uow.CompleteAsync();
    }

    private static TStatus? ParseStatus<TStatus>(string? status) where TStatus : struct, Enum
    {
        if (string.IsNullOrEmpty(status)) return null;
        if (!status.Contains(',') && Enum.TryParse<TStatus>(status, true, out var parsed) && Enum.IsDefined(parsed))
        {
            return parsed;
        }

        const string message = "请选择有效的业务状态。";
        throw new AbpValidationException(message, [new ValidationResult(message, ["status"])]);
    }

    private async Task CheckOperationsReadAccessAsync()
    {
        CurrentTenant.AssertHost();
        if (!await AuthorizationService.IsGrantedAsync(CollectionPermissions.Collections.Default)
            && !await AuthorizationService.IsGrantedAsync(CollectionPermissions.Network.Admin))
        {
            throw new AbpAuthorizationException();
        }
    }

    private static string? NormalizeRpcUrl(string? value)
    {
        var rpcUrl = value?.Trim();
        if (string.IsNullOrEmpty(rpcUrl)) return null;
        if (!ChainHttpTransport.IsAllowedEndpoint(rpcUrl))
        {
            throw new BusinessException(CollectionErrorCodes.InvalidRpcUrl);
        }

        return rpcUrl;
    }

    private async Task<string?> MaskUrlAsync(string? cipher)
    {
        if (string.IsNullOrEmpty(cipher)) return null;
        try
        {
            var url = _encryptor.Decrypt(cipher.StartsWith('\u0001') ? cipher[1..] : cipher, await RequireMasterKeyAsync());
            if (url == null) throw new InvalidOperationException("decrypt returned null");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                return "***";
            }
            var endpoint = new UriBuilder(uri.Scheme, uri.Host, uri.IsDefaultPort ? -1 : uri.Port);
            return endpoint.Uri.GetLeftPart(UriPartial.Authority) + "/***";
        }
        catch
        {
            return "***";
        }
    }

    private async Task<ColNetwork> RequireNetworkAsync(CollectionDbContext dbContext, Guid? networkId = null)
    {
        return await dbContext.Networks.Where(n => !networkId.HasValue || n.Id == networkId)
                   .OrderBy(n => n.CreationTime).FirstOrDefaultAsync()
               ?? throw new BusinessException(CollectionErrorCodes.DepositNotOpen);
    }

    private static async Task<ColNetwork> RequireAnkrNetworkAsync(CollectionDbContext dbContext, Guid? networkId)
    {
        return await dbContext.Networks.SingleOrDefaultAsync(network => network.Name == CollectionConsts.BscNetworkName
                   && (!networkId.HasValue || network.Id == networkId))
               ?? throw new BusinessException(CollectionErrorCodes.DepositNotOpen);
    }

    private async Task<string?> ReadProviderKeyAsync(string? cipher)
    {
        if (string.IsNullOrEmpty(cipher))
        {
            return null;
        }

        try
        {
            var masterKey = await _chainKeys.GetAsync();
            return masterKey == null ? null : HdKeyService.UnprotectPlain(cipher, masterKey, _encryptor);
        }
        catch (Exception ex) when (ex is InvalidOperationException or CryptographicException or FormatException)
        {
            return null;
        }
    }

    private async Task<ColToken> RequireTokenAsync(CollectionDbContext dbContext, string symbol, Guid? networkId = null)
    {
        var network = await RequireNetworkAsync(dbContext, networkId);
        return await dbContext.Tokens.FirstOrDefaultAsync(t => t.NetworkId == network.Id && t.Symbol == symbol)
               ?? throw new BusinessException(CollectionErrorCodes.DepositNotOpen).WithData("Symbol", symbol);
    }

    private async Task<string> RequireMasterKeyAsync()
    {
        return await _chainKeys.GetAsync()
               ?? throw new BusinessException(CollectionErrorCodes.MasterKeyMissing);
    }

    private static bool IsValidKeyShape(ChainApiKeyProvider provider, string key)
    {
        return provider switch
        {
            ChainApiKeyProvider.RpcBsc => Regex.IsMatch(key, "^[0-9a-fA-F]{64}$"),
            ChainApiKeyProvider.EtherscanV2 => Regex.IsMatch(key, "^[A-Za-z0-9]{34}$"),
            _ => false,
        };
    }

    private static bool IsValidPlatformKey(string? key) =>
        key == null || (key.Length <= 2048 && Regex.IsMatch(key, @"\A[A-Za-z0-9._~+/-]+=*\z"));

    private static bool IsValidAnkrGroup(string? group) =>
        group == null || (group.Length <= 128 && !group.Any(char.IsWhiteSpace));

    private ChainApiKeyDto ToApiKeyDto(ColChainApiKey k, string masterKey)
    {
        string masked;
        try
        {
            var plain = _encryptor.Decrypt(
                k.KeyCipher.StartsWith('\u0001') ? k.KeyCipher[1..] : k.KeyCipher, masterKey);
            masked = MaskApiKey(plain);
        }
        catch
        {
            masked = "****";
        }

        return new ChainApiKeyDto
        {
            Id = k.Id,
            Provider = k.Provider.ToString(),
            Label = k.Label,
            MaskedKey = masked,
            IsEnabled = k.IsEnabled,
            LastUsedAt = k.LastUsedAt,
            ConsecutiveFailures = k.ConsecutiveFailures,
            CreationTime = k.CreationTime,
        };
    }

    private static string MaskApiKey(string? plain) => plain is { Length: > 4 } ? "****" + plain[^4..] : "****";
}
