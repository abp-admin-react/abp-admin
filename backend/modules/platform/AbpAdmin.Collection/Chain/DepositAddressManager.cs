using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Modules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Volo.Abp;
using Volo.Abp.Domain.Services;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Security.Encryption;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace AbpAdmin.Collection.Chain;

public class DepositAddressManager : DomainService
{
    private readonly IDbContextProvider<CollectionDbContext> _dbContextProvider;
    private readonly IStringEncryptionService _encryptor;
    private readonly Volo.Abp.DistributedLocking.IAbpDistributedLock _distributedLock;
    private readonly IClock _clock;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IDeploymentModuleStateReader _moduleStates;
    private readonly ChainKeyProvider _chainKeyProvider;

    public DepositAddressManager(
        IDbContextProvider<CollectionDbContext> dbContextProvider,
        IStringEncryptionService encryptor,
        Volo.Abp.DistributedLocking.IAbpDistributedLock distributedLock,
        IClock clock,
        IUnitOfWorkManager unitOfWorkManager,
        IDeploymentModuleStateReader moduleStates,
        ChainKeyProvider chainKeyProvider)
    {
        _dbContextProvider = dbContextProvider;
        _encryptor = encryptor;
        _distributedLock = distributedLock;
        _clock = clock;
        _unitOfWorkManager = unitOfWorkManager;
        _moduleStates = moduleStates;
        _chainKeyProvider = chainKeyProvider;
    }

    private string? MasterKey => _masterKey;
    private string? _masterKey;

    public DepositAddressManager WithMasterKey(string? masterKey)
    {
        _masterKey = masterKey;
        return this;
    }

    internal async Task<(Guid Id, int? EstimatedArrivalMinutes)> ResolveBscDepositNetworkAsync()
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var network = await dbContext.Networks
            .Where(n => n.Name == CollectionConsts.BscNetworkName)
            .Select(n => new { n.Id, n.ChainId, n.EstimatedArrivalMinutes })
            .FirstOrDefaultAsync();
        await uow.CompleteAsync();
        if (network == null)
        {
            throw new BusinessException(CollectionErrorCodes.DepositNotOpen);
        }

        return (network.Id, network.ChainId == CollectionConsts.BscMainnetChainId
            ? network.EstimatedArrivalMinutes ?? CollectionConsts.DefaultEstimatedArrivalMinutes
            : null);
    }

    public async Task<Guid> ResolveBscNetworkIdAsync() => (await ResolveBscDepositNetworkAsync()).Id;

    internal async Task<(string Address, bool Enabled, string? Notice, int? EstimatedArrivalMinutes)>
        GetBscAddressForDepositAsync(Guid userId)
    {
        await CheckDepositAdmissionAsync();
        var (networkId, estimatedArrivalMinutes) = await ResolveBscDepositNetworkAsync();
        WithMasterKey(await _chainKeyProvider.GetAsync());
        var (address, enabled, notice) = await GetOrDeriveCoreAsync(networkId, userId);
        return (address, enabled, notice, estimatedArrivalMinutes);
    }

    public virtual async Task<(string Address, bool Enabled, string? Notice)> GetOrDeriveAsync(Guid networkId, Guid userId)
    {
        await CheckDepositAdmissionAsync();
        return await GetOrDeriveCoreAsync(networkId, userId);
    }

    private async Task CheckDepositAdmissionAsync()
    {
        if (!(await _moduleStates.GetAsync()).IsEnabled(DeploymentModuleIds.Chain))
        {
            throw new BusinessException(DeploymentModuleErrorCodes.Disabled)
                .WithData("ModuleId", DeploymentModuleIds.Chain);
        }
    }

    private async Task<(string Address, bool Enabled, string? Notice)> GetOrDeriveCoreAsync(Guid networkId, Guid userId)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var dbContext = await _dbContextProvider.GetDbContextAsync();

        var network = await dbContext.Networks.FirstOrDefaultAsync(n => n.Id == networkId);
        if (network == null)
        {
            throw new BusinessException(CollectionErrorCodes.DepositNotOpen);
        }

        var existing = await dbContext.DepositAddresses
            .FirstOrDefaultAsync(a => a.UserId == userId && a.NetworkId == network.Id && !a.IsRetired);

        var scanEverRan = await dbContext.Tokens.AnyAsync(t => t.NetworkId == network.Id && t.LastScannedBlock != null);

        if (existing != null)
        {
            var enabled = scanEverRan && await dbContext.Tokens.AnyAsync(
                t => t.NetworkId == network.Id && t.VaultAddress != null);
            await uow.CompleteAsync();
            return (existing.Address, enabled,
                enabled ? null : "充值尚未开放：扫链成功跑过一轮之前不提供充值服务。");
        }

        if (!scanEverRan)
        {
            throw new BusinessException(CollectionErrorCodes.DepositNotOpen);
        }

        if (string.IsNullOrEmpty(network.MnemonicCipher))
        {
            throw new BusinessException(CollectionErrorCodes.DepositNotOpen)
                .WithData("Reason", "助记词未初始化");
        }

        if (MasterKey == null)
        {
            throw new BusinessException(CollectionErrorCodes.DepositNotOpen)
                .WithData("Reason", "主密钥未配置");
        }

        var lockKey = CollectionConsts.MnemonicLockKey;
        await using var handle = await _distributedLock.TryAcquireAsync(lockKey, timeout: TimeSpan.FromSeconds(5));
        if (handle == null)
        {
            throw new BusinessException(CollectionErrorCodes.TryAgain)
                .WithData("Action", "地址派生进行中，请稍后重试");
        }

        existing = await dbContext.DepositAddresses
            .FirstOrDefaultAsync(a => a.UserId == userId && a.NetworkId == network.Id && !a.IsRetired);
        if (existing != null)
        {
            await uow.CompleteAsync();
            return (existing.Address, true, null);
        }

        for (var attempt = 0; attempt < 10; attempt++)
        {
            if (attempt > 0)
            {
                await Task.Delay(150 * attempt, CancellationToken.None);
            }

            using (var attemptUow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
            {
                try
                {
                    var attemptDbContext = await _dbContextProvider.GetDbContextAsync();
                    var maxIndex = await attemptDbContext.DepositAddresses
                        .Where(a => a.NetworkId == networkId)
                        .MaxAsync(a => (int?)a.AddressIndex);
                    var keyState = await attemptDbContext.Networks
                        .Where(n => n.Id == networkId)
                        .Select(n => new { n.MnemonicCipher, n.LegacyAddressIndexHighWaterMark })
                        .FirstAsync();
                    if (keyState.MnemonicCipher == null)
                    {
                        throw new BusinessException(CollectionErrorCodes.DepositNotOpen);
                    }

                    var lastIndex = Math.Max(maxIndex ?? 1, keyState.LegacyAddressIndexHighWaterMark ?? 1);
                    if (lastIndex == int.MaxValue)
                    {
                        throw new BusinessException(CollectionErrorCodes.DepositNotOpen);
                    }
                    var nextIndex = lastIndex + 1;
                    using var mnemonic = HdKeyService.Unprotect(keyState.MnemonicCipher, MasterKey, _encryptor);
                    var address = HdKeyService.DeriveAddress(mnemonic.Words, nextIndex);

                    var entity = new ColDepositAddress(GuidGenerator.Create())
                    {
                        UserId = userId,
                        NetworkId = networkId,
                        Address = address,
                        AddressIndex = nextIndex,
                        CreationTime = _clock.Now,
                    };
                    await attemptDbContext.DepositAddresses.AddAsync(entity);
                    await attemptDbContext.SaveChangesAsync();

                    await attemptUow.CompleteAsync();
                    Logger.LogInformation("用户 {UserId} 派生充值地址（index={Index}）", userId, nextIndex);
                    return (address, true, null);
                }
                catch (DbUpdateException ex) when (
                    ex.InnerException is PostgresException pg && pg.SqlState == "23505")
                {
                    Logger.LogWarning("派生撞索引（attempt={Attempt}），退避后重试", attempt);
                }
            }
        }

        throw new BusinessException(CollectionErrorCodes.TryAgain)
            .WithData("Reason", "地址派生并发冲突未收敛，请稍后重试");
    }
}
