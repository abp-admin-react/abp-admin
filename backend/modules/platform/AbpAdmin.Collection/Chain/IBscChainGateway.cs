using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace AbpAdmin.Collection.Chain;

public record TokenTransferLog(
    string TxHash,
    int LogIndex,
    string From,
    string To,
    string RawAmount,
    long BlockNumber);

public record TransactionReceipt(
    string TxHash,
    long? BlockNumber,
    int? Status,
    BigInteger? GasUsed = null,
    BigInteger? EffectiveGasPriceWei = null);

public sealed record SignedChainTransaction(
    string Hash,
    string RawHex,
    BigInteger? GasPriceWei = null,
    int? GasLimit = null);

public sealed record ChainCallSimulationResult(bool Success, bool Reverted, string? ErrorMessage)
{
    public static readonly ChainCallSimulationResult Succeeded = new(true, false, null);
    public static ChainCallSimulationResult Revert(string? error) => new(false, true, error);
    public static ChainCallSimulationResult Indeterminate(string? error) => new(false, false, error);
}

public record AddressTransferPage(
    IReadOnlyList<TokenTransferLog> Logs,
    bool Incomplete,
    bool HasUnresolvedLogs = false);

public interface IBscChainGateway
{
    Task<long> GetLatestBlockNumberAsync(CancellationToken ct = default);

    Task<(IReadOnlyList<TokenTransferLog> Logs, bool Complete)> GetTransferLogsAsync(
        string contractAddress, long fromBlock, long toBlock, CancellationToken ct = default);

    async Task<(IReadOnlyList<TokenTransferLog> Logs, bool Complete)> GetFilteredTransferLogsAsync(
        string contractAddress, string? fromAddress, string? toAddress, long fromBlock, long toBlock,
        CancellationToken ct = default)
    {
        var (logs, complete) = await GetTransferLogsAsync(contractAddress, fromBlock, toBlock, ct);
        var filtered = logs.Where(l =>
                (fromAddress == null || string.Equals(l.From, fromAddress, StringComparison.OrdinalIgnoreCase))
                && (toAddress == null || string.Equals(l.To, toAddress, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return (filtered, complete);
    }

    Task<AddressTransferPage> GetTransfersForAddressAsync(
        string contractAddress, string address, long fromBlock, long toBlock,
        int page, int pageSize, CancellationToken ct = default);

    Task<string> GetTokenBalanceRawAsync(string contractAddress, string address, CancellationToken ct = default);

    Task<string> GetTokenBalanceRawAtBlockAsync(string contractAddress, string address, long block, CancellationToken ct = default);

    Task<decimal> GetBnbBalanceAsync(string address, CancellationToken ct = default);

    Task<long> GetTransactionCountAsync(string address, CancellationToken ct = default);

    Task<long> GetTransactionCountLatestAsync(string address, CancellationToken ct = default)
        => GetTransactionCountAsync(address, ct);

    Task<long?> GetTransactionCountAtBlockAsync(string address, long block, CancellationToken ct = default)
        => Task.FromResult<long?>(null);

    Task<TransactionReceipt> GetTransactionReceiptAsync(string txHash, CancellationToken ct = default);

    Task<(IReadOnlyList<TokenTransferLog> Logs, bool Complete)> GetReceiptTransferLogsAsync(
        string txHash, string contractAddress, long block, CancellationToken ct = default)
        => GetTransferLogsAsync(contractAddress, block, block, ct);

    Task<long?> GetTransactionNonceAsync(string txHash, CancellationToken ct = default);

    Task<long?> GetTransactionNonceForSenderAsync(string txHash, string sender, CancellationToken ct = default)
        => Task.FromResult<long?>(null);

    Task<BigInteger?> GetTransactionGasPriceWeiAsync(string txHash, CancellationToken ct = default)
        => Task.FromResult<BigInteger?>(null);

    Task<ChainCallSimulationResult> SimulateCallAsync(
        string from, string to, string dataHex, CancellationToken ct = default)
        => Task.FromResult(ChainCallSimulationResult.Succeeded);

    Task<SignedChainTransaction> PrepareTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        CancellationToken ct = default);

    Task<SignedChainTransaction> PrepareTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        BigInteger? gasPriceWei, CancellationToken ct = default)
        => PrepareTransactionAsync(privateKey, to, dataHex, valueWei, chainId, nonce, ct);

    Task BroadcastTransactionAsync(SignedChainTransaction transaction, CancellationToken ct = default);

    Task<string> SendTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        CancellationToken ct = default);

    async Task<string> SendTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        BigInteger? gasPriceWei, CancellationToken ct = default)
    {
        var signed = await PrepareTransactionAsync(privateKey, to, dataHex, valueWei, chainId, nonce, gasPriceWei, ct);
        await BroadcastTransactionAsync(signed, ct);
        return signed.Hash;
    }

    Task<decimal> GetGasPriceGweiAsync(CancellationToken ct = default);

    async Task<BigInteger> GetGasPriceWeiAsync(CancellationToken ct = default)
        => BscGasPricePolicy.GweiToWei(await GetGasPriceGweiAsync(ct));

    Task<string> GetCodeAsync(string address, CancellationToken ct = default)
        => Task.FromResult("0x");

    async Task<(bool Confirmed, string Code, bool Disagreement)> VerifyDeployedCodeAsync(
        string address, CancellationToken ct = default)
    {
        var first = await GetCodeAsync(address, ct);
        if (!BscGasPricePolicy.HasDeployedCode(first))
        {
            return (false, first, false);
        }

        var second = await GetCodeAsync(address, ct);
        if (BscGasPricePolicy.HasDeployedCode(second))
        {
            return (true, first, false);
        }

        return (false, first, true);
    }
}
