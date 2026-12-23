using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Chain;
using AbpAdmin.Collection.Contracts;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Entities;
using AbpAdmin.Collection.Settings;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.Domain.Services;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Security.Encryption;
using Volo.Abp.Settings;

namespace AbpAdmin.Collection.Withdrawals;

public record WithdrawHotWallet(ColNetwork Network, string Address, string KeyCipher)
{
    public string DecryptKey(string masterKey, IStringEncryptionService encryptor)
    {
        return HdKeyService.UnprotectPlain(KeyCipher, masterKey, encryptor)
               ?? throw new BusinessException(CollectionErrorCodes.HotWalletNotConfigured)
                   .WithData("Reason", "key cipher decrypt failed (master key rotated?)");
    }
}

public class WithdrawGuard : DomainService
{
    private readonly IDbContextProvider<CollectionDbContext> _dbContextProvider;
    private readonly ISettingProvider _settings;
    private readonly ChainAlertService _alerts;
    private readonly IStringEncryptionService _encryptor;
    private readonly ChainKeyProvider _chainKeyProvider;

    public WithdrawGuard(
        IDbContextProvider<CollectionDbContext> dbContextProvider,
        ISettingProvider settings,
        ChainAlertService alerts,
        IStringEncryptionService encryptor,
        ChainKeyProvider chainKeyProvider)
    {
        _dbContextProvider = dbContextProvider;
        _settings = settings;
        _alerts = alerts;
        _encryptor = encryptor;
        _chainKeyProvider = chainKeyProvider;
    }

    public virtual async Task<WithdrawHotWallet?> LoadAsync(CancellationToken ct = default)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var network = await NetworkQuery(dbContext).AsNoTracking().FirstOrDefaultAsync(ct);
        if (network == null || string.IsNullOrEmpty(network.WithdrawVaultAddress)
            || string.IsNullOrEmpty(network.WithdrawVaultKeyCipher))
        {
            return null;
        }

        return new WithdrawHotWallet(network, network.WithdrawVaultAddress!, network.WithdrawVaultKeyCipher!);
    }

    internal static IOrderedQueryable<ColNetwork> NetworkQuery(CollectionDbContext dbContext) =>
        dbContext.Networks.OrderBy(network => network.CreationTime).ThenBy(network => network.Id);

    public virtual async Task EnsureCanPayAsync(
        WithdrawHotWallet wallet, IBscChainGateway gateway, ColToken token,
        decimal actualAmount, CancellationToken ct = default)
    {
        var raw = await gateway.GetTokenBalanceRawAsync(token.ContractAddress, wallet.Address, ct);
        var balance = DepositScanManager.TryScaleRaw(raw, token.Decimals, out var overflow);
        if (overflow || balance == null)
        {
            throw new BusinessException(CollectionErrorCodes.HotWalletInsolvent)
                .WithData("Reason", "balance scale overflow");
        }

        var floor = await _settings.GetDecimalAsync(CollectionSettings.Withdraw.HotWalletUsdtFloor, WithdrawDefaults.HotWalletUsdtFloor);
        if (balance < floor)
        {
            await _alerts.RaiseAsync(null, "提现热钱包熔断",
                $"热钱包 {wallet.Address} {token.Symbol} 余额 {balance:0.######} 低于熔断地板 {floor:0.######}，" +
                "涉及该币种的提现操作受限，请补币后重试。");
            throw new BusinessException(CollectionErrorCodes.WithdrawBreakerOpen)
                .WithData("Balance", CollectionAmounts.Format(balance.Value))
                .WithData("Floor", CollectionAmounts.Format(floor));
        }

        if (balance < actualAmount)
        {
            throw new BusinessException(CollectionErrorCodes.HotWalletInsolvent)
                .WithData("Balance", CollectionAmounts.Format(balance.Value))
                .WithData("Amount", CollectionAmounts.Format(actualAmount));
        }

        var minBnb = await _settings.GetDecimalAsync(CollectionSettings.Withdraw.MinHotWalletBnb, WithdrawDefaults.MinHotWalletBnb);
        var bnb = await gateway.GetBnbBalanceAsync(wallet.Address, ct);
        if (bnb < minBnb)
        {
            await _alerts.RaiseAsync(null, "提现热钱包 BNB 不足",
                $"热钱包 {wallet.Address} BNB {bnb:0.######} 低于门槛 {minBnb:0.######}，本次提现检查未通过。");
            throw new BusinessException(CollectionErrorCodes.HotWalletGasShort)
                .WithData("Bnb", bnb.ToString("0.######"))
                .WithData("Min", minBnb.ToString("0.######"));
        }
    }

    public virtual async Task<WithdrawHotWalletStatusDto> GetStatusAsync(IBscChainGateway gateway, CancellationToken ct = default)
    {
        var wallet = await LoadAsync(ct);
        if (wallet == null)
        {
            return new WithdrawHotWalletStatusDto { Configured = false };
        }

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        var tokens = await dbContext.Tokens.AsNoTracking()
            .Where(t => t.NetworkId == wallet.Network.Id && t.IsEnabled).ToListAsync(ct);
        var floor = await _settings.GetDecimalAsync(CollectionSettings.Withdraw.HotWalletUsdtFloor, WithdrawDefaults.HotWalletUsdtFloor);
        var minBnb = await _settings.GetDecimalAsync(CollectionSettings.Withdraw.MinHotWalletBnb, WithdrawDefaults.MinHotWalletBnb);

        var dto = new WithdrawHotWalletStatusDto
        {
            Configured = true,
            Address = wallet.Address,
            UsdtFloor = CollectionAmounts.Format(floor),
            MinBnb = CollectionAmounts.Format(minBnb),
            Bnb = CollectionAmounts.Format(await gateway.GetBnbBalanceAsync(wallet.Address, ct)),
            BreakerOpen = tokens.Count == 0,
        };
        foreach (var token in tokens)
        {
            var raw = await gateway.GetTokenBalanceRawAsync(token.ContractAddress, wallet.Address, ct);
            var scaled = DepositScanManager.TryScaleRaw(raw, token.Decimals, out var overflow);
            var value = overflow || scaled == null ? 0m : scaled.Value;
            dto.TokenBalances[token.Symbol] = CollectionAmounts.Format(value);
            if (value < floor)
            {
                dto.BreakerOpen = true;
            }
        }

        return dto;
    }

    public virtual async Task<string> ProtectKeyAsync(string privateKey)
    {
        var masterKey = await _chainKeyProvider.GetAsync()
                        ?? throw new BusinessException(CollectionErrorCodes.MasterKeyMissing);
        return HdKeyService.Protect(privateKey.Trim(), masterKey, _encryptor);
    }
}

public class WithdrawHotWalletStatusDto
{
    public bool Configured { get; set; }

    public string? Address { get; set; }

    public string UsdtFloor { get; set; } = default!;

    public string MinBnb { get; set; } = default!;

    public string Bnb { get; set; } = default!;

    public bool BreakerOpen { get; set; }

    public System.Collections.Generic.Dictionary<string, string> TokenBalances { get; set; } = new();
}
