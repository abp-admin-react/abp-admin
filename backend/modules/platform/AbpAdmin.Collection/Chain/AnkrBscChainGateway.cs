using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;

namespace AbpAdmin.Collection.Chain;

public class AnkrBscChainGateway : IBscChainGateway
{
    public const string TransferTopic = "0xddf252ad1be2c89b69c2b068fc378daa952ba7f163c4a11628f55a4df523b3ef";

    public const double TruncateRatio = 0.8;

    public const string AnkrBscRpcUrlBase = "https://rpc.ankr.com/bsc/";
    public const string DefaultEtherscanV2Endpoint = "https://api.etherscan.io/v2/api";

    public const string EtherscanApiKeyParam = "apikey=";

    internal static string BuildEtherscanUrl(string endpoint, string query)
    {
        var queryStart = endpoint.IndexOf('?');
        var parameters = QueryHelpers.ParseQuery(queryStart >= 0 ? endpoint[queryStart..] : null);
        if (!parameters.ContainsKey("chainid"))
        {
            endpoint = QueryHelpers.AddQueryString(endpoint, "chainid", "56");
        }
        if (!parameters.ContainsKey("module"))
        {
            endpoint = QueryHelpers.AddQueryString(endpoint, "module", "account");
        }
        if (!parameters.ContainsKey("action"))
        {
            endpoint = QueryHelpers.AddQueryString(endpoint, "action", "tokentx");
        }
        return endpoint + query;
    }

    private readonly HttpClient _http;
    private readonly ILogger<AnkrBscChainGateway> _logger;
    private readonly string[] _rpcEndpoints;
    private readonly string[] _etherscanEndpoints;
    private readonly int _nodeLogResultCap;
    private readonly int _rpcStart;
    private readonly int _etherscanStart;

    public AnkrBscChainGateway(
        HttpClient http, string[] rpcEndpoints, string[] etherscanEndpoints, int nodeLogResultCap,
        int rpcStartOffset, int etherscanStartOffset, ILogger<AnkrBscChainGateway> logger)
    {
        if (rpcEndpoints.Length == 0)
        {
            throw new ArgumentException("至少配置一个 RPC 端点。");
        }

        _http = http;
        _rpcEndpoints = rpcEndpoints;
        _etherscanEndpoints = etherscanEndpoints;
        _nodeLogResultCap = nodeLogResultCap;
        _rpcStart = ((rpcStartOffset % rpcEndpoints.Length) + rpcEndpoints.Length) % rpcEndpoints.Length;
        _etherscanStart = etherscanEndpoints.Length == 0 ? 0
            : ((etherscanStartOffset % etherscanEndpoints.Length) + etherscanEndpoints.Length) % etherscanEndpoints.Length;
        _logger = logger;
    }

    public async Task<long> GetLatestBlockNumberAsync(CancellationToken ct = default)
    {
        var result = await RpcAsync("eth_blockNumber", Array.Empty<object>(), ct);
        return Convert.ToInt64(result!.Value.GetString()!, 16);
    }

    public Task<(IReadOnlyList<TokenTransferLog> Logs, bool Complete)> GetTransferLogsAsync(
        string contractAddress, long fromBlock, long toBlock, CancellationToken ct = default)
        => GetFilteredTransferLogsAsync(contractAddress, null, null, fromBlock, toBlock, ct);

    public async Task<(IReadOnlyList<TokenTransferLog> Logs, bool Complete)> GetFilteredTransferLogsAsync(
        string contractAddress, string? fromAddress, string? toAddress, long fromBlock, long toBlock,
        CancellationToken ct = default)
    {
        var topics = BuildTransferTopics(fromAddress, toAddress);
        var parameters = new Dictionary<string, object>
        {
            ["fromBlock"] = ToHex(fromBlock),
            ["toBlock"] = ToHex(toBlock),
            ["address"] = contractAddress,
            ["topics"] = topics,
        };

        JsonElement result;
        try
        {
            result = (await RpcAsync("eth_getLogs", new object[] { parameters }, ct))!.Value;
        }
        catch (Exception ex) when (ex is ChainRpcException || ex is InvalidOperationException)
        {
            _logger.LogWarning(ex, "getLogs 未读完（{From}..{To}）", fromBlock, toBlock);
            return (Array.Empty<TokenTransferLog>(), false);
        }

        var logs = new List<TokenTransferLog>();
        foreach (var log in result.EnumerateArray())
        {
            if (!MatchesContract(log, "address", contractAddress))
            {
                continue;
            }
            var txHash = log.GetProperty("transactionHash").GetString()!.ToLowerInvariant();
            var blockNumber = Convert.ToInt64(log.GetProperty("blockNumber").GetString()![2..], 16);
            if (ParseRpcTransfer(log, txHash, blockNumber) is { } transfer)
            {
                if (fromAddress != null && !string.Equals(transfer.From, fromAddress, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (toAddress != null && !string.Equals(transfer.To, toAddress, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                logs.Add(transfer);
            }
        }

        var resultCount = result.GetArrayLength();
        var complete = resultCount < TruncateRatio * _nodeLogResultCap;
        if (!complete)
        {
            _logger.LogWarning(
                "getLogs 返回 {Count} 条达到上限八成（cap={Cap}），区间 {From}..{To} 视为未读完",
                resultCount, _nodeLogResultCap, fromBlock, toBlock);
        }

        return (logs, complete);
    }

    private static object?[] BuildTransferTopics(string? fromAddress, string? toAddress)
    {
        var fromTopic = string.IsNullOrWhiteSpace(fromAddress)
            ? null
            : "0x" + fromAddress.Trim().ToLowerInvariant().TrimStart('0', 'x').PadLeft(64, '0');
        var toTopic = string.IsNullOrWhiteSpace(toAddress)
            ? null
            : "0x" + toAddress.Trim().ToLowerInvariant().TrimStart('0', 'x').PadLeft(64, '0');
        if (toTopic != null)
        {
            return [TransferTopic, fromTopic, toTopic];
        }
        if (fromTopic != null)
        {
            return [TransferTopic, fromTopic];
        }
        return [TransferTopic];
    }

    public async Task<AddressTransferPage> GetTransfersForAddressAsync(
        string contractAddress, string address, long fromBlock, long toBlock,
        int page, int pageSize, CancellationToken ct = default)
    {
        if (_etherscanEndpoints.Length == 0)
        {
            throw new ChainRpcException("Etherscan 查询不可用，请配置启用的节点密钥。");
        }

        var query = $"&contractaddress={contractAddress}&address={address}" +
                    $"&startblock={fromBlock}&endblock={toBlock}" +
                    $"&page={page}&offset={pageSize}&sort=asc";
        for (var attempt = 0; attempt < _etherscanEndpoints.Length; attempt++)
        {
            var idx = (_etherscanStart + attempt) % _etherscanEndpoints.Length;
            using var resp = await _http.GetAsync(BuildEtherscanUrl(_etherscanEndpoints[idx], query), ct);
            if (IsKeyWorthRotating(resp.StatusCode))
            {
                if (attempt < _etherscanEndpoints.Length - 1)
                {
                    _logger.LogWarning("Etherscan key#{Idx} HTTP {Status}，切下一把", idx, (int)resp.StatusCode);
                    continue;
                }
            }

            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            var status = root.GetProperty("status").GetString();
            var items = root.GetProperty("result");
            if (status != "1")
            {
                var reason = root.TryGetProperty("message", out var m) ? m.GetString() : null;
                if (root.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String)
                {
                    reason += " " + r.GetString();
                }

                if (IsQuotaOrAuthMessage(reason) && attempt < _etherscanEndpoints.Length - 1)
                {
                    _logger.LogWarning("Etherscan key#{Idx} 额度不足或认证失败，切下一把", idx);
                    continue;
                }

                if (items.ValueKind == JsonValueKind.Array && items.GetArrayLength() == 0
                    && string.Equals(reason, "No transactions found", StringComparison.OrdinalIgnoreCase))
                {
                    return new AddressTransferPage(Array.Empty<TokenTransferLog>(), false);
                }

                throw new ChainRpcException("Etherscan 拒绝了转账记录查询。");
            }

            return await ParseEtherscanTransfersAsync(items, contractAddress, address, fromBlock, toBlock, pageSize, ct);
        }

        throw new ChainRpcException("etherscan-v2: 轮换循环意外退出");
    }

    private async Task<AddressTransferPage> ParseEtherscanTransfersAsync(
        JsonElement items, string contractAddress, string address, long fromBlock, long toBlock,
        int pageSize, CancellationToken ct)
    {
        var logs = new Dictionary<(string TxHash, int LogIndex), TokenTransferLog>();
        var receiptHashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in items.EnumerateArray())
        {
            var txHash = t.GetProperty("hash").GetString()!.ToLowerInvariant();
            if (!MatchesContract(t, "contractAddress", contractAddress)
                || !t.TryGetProperty("logIndex", out var index) || !TryReadLogIndex(index, out var logIndex))
            {
                receiptHashes.Add(txHash);
                continue;
            }

            logs[(txHash, logIndex)] = new TokenTransferLog(txHash, logIndex,
                t.GetProperty("from").GetString()!, t.GetProperty("to").GetString()!,
                t.GetProperty("value").GetString()!, long.Parse(t.GetProperty("blockNumber").GetString()!));
        }

        var unresolved = false;
        foreach (var hash in receiptHashes)
        {
            var transfers = await ReadReceiptTransfersAsync(hash, contractAddress, address, fromBlock, toBlock, ct);
            if (transfers.Count == 0)
            {
                unresolved = true;
                continue;
            }

            foreach (var transfer in transfers)
            {
                logs[(transfer.TxHash, transfer.LogIndex)] = transfer;
            }
        }

        return new AddressTransferPage(logs.Values.ToList(), items.GetArrayLength() >= pageSize, unresolved);
    }

    private async Task<IReadOnlyList<TokenTransferLog>> ReadReceiptTransfersAsync(
        string hash, string contractAddress, string address, long fromBlock, long toBlock, CancellationToken ct)
    {
        var (logs, _) = await ReadReceiptTransfersCoreAsync(hash, contractAddress, fromBlock, toBlock, ct);
        return logs.Where(transfer => string.Equals(transfer.From, address, StringComparison.OrdinalIgnoreCase)
            || string.Equals(transfer.To, address, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public Task<(IReadOnlyList<TokenTransferLog> Logs, bool Complete)> GetReceiptTransferLogsAsync(
        string txHash, string contractAddress, long block, CancellationToken ct = default)
        => ReadReceiptTransfersCoreAsync(txHash, contractAddress, block, block, ct);

    private async Task<(IReadOnlyList<TokenTransferLog> Logs, bool Complete)> ReadReceiptTransfersCoreAsync(
        string hash, string contractAddress, long fromBlock, long toBlock, CancellationToken ct)
    {
        try
        {
            var result = await RpcAsync("eth_getTransactionReceipt", new object[] { hash }, ct);
            if (result is not { ValueKind: JsonValueKind.Object } receipt
                || !string.Equals(receipt.GetProperty("transactionHash").GetString(), hash, StringComparison.OrdinalIgnoreCase)
                || receipt.GetProperty("status").GetString() != "0x1")
            {
                return (Array.Empty<TokenTransferLog>(), false);
            }

            var block = Convert.ToInt64(receipt.GetProperty("blockNumber").GetString()![2..], 16);
            if (block < fromBlock || block > toBlock)
            {
                return (Array.Empty<TokenTransferLog>(), false);
            }

            var transfers = new List<TokenTransferLog>();
            foreach (var log in receipt.GetProperty("logs").EnumerateArray())
            {
                if (MatchesContract(log, "address", contractAddress)
                    && ParseRpcTransfer(log, hash, block) is { } transfer)
                {
                    transfers.Add(transfer);
                }
            }

            return (transfers, true);
        }
        catch (Exception ex) when (ex is HttpRequestException or ChainRpcException or JsonException
            or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException or ArgumentOutOfRangeException)
        {
            _logger.LogWarning("交易 {TxHash} 的回执无法确认 Transfer 日志索引：{ErrorType}", hash, ex.GetType().Name);
            return (Array.Empty<TokenTransferLog>(), false);
        }
    }

    private static TokenTransferLog? ParseRpcTransfer(JsonElement log, string hash, long block)
    {
        if (log.TryGetProperty("removed", out var removed) && removed.ValueKind == JsonValueKind.True)
        {
            return null;
        }

        var topics = log.GetProperty("topics");
        if (topics.GetArrayLength() < 3 || !string.Equals(topics[0].GetString(), TransferTopic, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!TryReadLogIndex(log.GetProperty("logIndex"), out var logIndex))
        {
            throw new FormatException("Transfer 日志缺少有效的 logIndex。");
        }

        var from = ToAddress(topics[1].GetString()!);
        var to = ToAddress(topics[2].GetString()!);
        var amount = HexToDecimalString(log.GetProperty("data").GetString()!);
        return new TokenTransferLog(hash, logIndex, from, to, amount, block);
    }

    private static bool MatchesContract(JsonElement log, string field, string contractAddress) =>
        log.TryGetProperty(field, out var address) && address.ValueKind == JsonValueKind.String
            && string.Equals(address.GetString(), contractAddress, StringComparison.OrdinalIgnoreCase);

    private static bool TryReadLogIndex(JsonElement value, out int index)
    {
        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.TryGetInt32(out index) && index >= 0;
        }

        index = -1;
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } text)
        {
            return false;
        }

        return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? int.TryParse(text.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out index) && index >= 0
            : int.TryParse(text, System.Globalization.NumberStyles.None, null, out index);
    }

    public Task<string> GetTokenBalanceRawAsync(string contractAddress, string address, CancellationToken ct = default)
        => ReadTokenBalanceAsync(contractAddress, address, "latest", ct);

    public Task<string> GetTokenBalanceRawAtBlockAsync(string contractAddress, string address, long block, CancellationToken ct = default)
        => ReadTokenBalanceAsync(contractAddress, address, $"0x{block:x}", ct);

    private async Task<string> ReadTokenBalanceAsync(string contractAddress, string address, string blockTag, CancellationToken ct)
    {
        // 外部约束：ERC20 balanceOf 要求地址占满 32 字节。修改风险：补位不足会让节点拒绝调用。
        var data = "0x70a08231" + address.ToLowerInvariant().TrimStart('0', 'x').PadLeft(64, '0');
        var result = await RpcAsync("eth_call", new object[] { new Dictionary<string, string> { ["to"] = contractAddress, ["data"] = data }, blockTag }, ct);
        if (result is not { ValueKind: JsonValueKind.String } value || value.GetString() is not { Length: 66 } word
            || !word.StartsWith("0x", StringComparison.Ordinal) || word.AsSpan(2).ContainsAnyExcept("0123456789abcdefABCDEF"))
            throw new ChainRpcException("balanceOf 未返回完整的 uint256 ABI 字。");
        return HexToDecimalString(word);
    }

    public async Task<decimal> GetBnbBalanceAsync(string address, CancellationToken ct = default)
    {
        var result = await RpcAsync("eth_getBalance", new object[] { address, "latest" }, ct);
        return HexWeiToEther(result!.Value.GetString()!);
    }

    public async Task<long> GetTransactionCountAsync(string address, CancellationToken ct = default)
    {
        var result = await RpcAsync("eth_getTransactionCount", new object[] { address, "pending" }, ct);
        return Convert.ToInt64(result!.Value.GetString()!, 16);
    }

    public async Task<long> GetTransactionCountLatestAsync(string address, CancellationToken ct = default)
    {
        var result = await RpcAsync("eth_getTransactionCount", new object[] { address, "latest" }, ct);
        return Convert.ToInt64(result!.Value.GetString()!, 16);
    }

    public async Task<long?> GetTransactionCountAtBlockAsync(string address, long block, CancellationToken ct = default)
    {
        var result = await RpcAsync("eth_getTransactionCount", new object[] { address, $"0x{block:x}" }, ct);
        var quantity = result?.GetString();
        return string.IsNullOrWhiteSpace(quantity) ? null : Convert.ToInt64(quantity, 16);
    }

    public async Task<TransactionReceipt> GetTransactionReceiptAsync(string txHash, CancellationToken ct = default)
    {
        JsonElement? result;
        try
        {
            result = await RpcAsync("eth_getTransactionReceipt", new object[] { txHash }, ct);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new ChainRpcException("节点返回的交易回执 JSON 无效。");
        }

        if (result is { ValueKind: JsonValueKind.Null })
        {
            return new TransactionReceipt(txHash, null, null);
        }

        if (result is not { ValueKind: JsonValueKind.Object } value
            || !MatchesContract(value, "transactionHash", txHash)
            || !TryReadReceiptQuantity(value, "blockNumber", out var block)
            || !TryReadReceiptQuantity(value, "status", out var status)
            || status is not (0 or 1))
        {
            throw new ChainRpcException("节点返回的交易回执缺少有效的哈希、区块号或状态。");
        }

        var gasUsed = TryReadOptionalHexBigInteger(value, "gasUsed");
        var effectivePrice = TryReadOptionalHexBigInteger(value, "effectiveGasPrice")
                             ?? TryReadOptionalHexBigInteger(value, "gasPrice");
        return new TransactionReceipt(txHash, block, (int)status, gasUsed, effectivePrice);
    }

    private static BigInteger? TryReadOptionalHexBigInteger(JsonElement obj, string field)
    {
        if (!obj.TryGetProperty(field, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = prop.GetString();
        if (string.IsNullOrWhiteSpace(text) || !text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return HexStringToBigInteger(text);
    }

    private static bool TryReadReceiptQuantity(JsonElement receipt, string field, out long quantity)
    {
        quantity = -1;
        return receipt.TryGetProperty(field, out var value)
               && value.ValueKind == JsonValueKind.String
               && value.GetString() is { Length: > 2 } hex
               && hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
               && long.TryParse(hex.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out quantity)
               && quantity >= 0;
    }

    public Task<long?> GetTransactionNonceAsync(string txHash, CancellationToken ct = default)
        => ReadTransactionNonceAsync(txHash, null, ct);

    public Task<long?> GetTransactionNonceForSenderAsync(string txHash, string sender, CancellationToken ct = default)
        => ReadTransactionNonceAsync(txHash, sender, ct);

    public async Task<BigInteger?> GetTransactionGasPriceWeiAsync(string txHash, CancellationToken ct = default)
    {
        var result = await RpcAsync("eth_getTransactionByHash", new object[] { txHash }, ct);
        if (result is null || result.Value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var priceHex = result.Value.TryGetProperty("gasPrice", out var price) && price.ValueKind == JsonValueKind.String
            ? price.GetString()
            : null;
        return string.IsNullOrWhiteSpace(priceHex) ? null : HexStringToBigInteger(priceHex);
    }

    public async Task<ChainCallSimulationResult> SimulateCallAsync(
        string from, string to, string dataHex, CancellationToken ct = default)
    {
        try
        {
            var result = await RpcAsync(
                "eth_call",
                new object[] { new Dictionary<string, string> { ["from"] = from, ["to"] = to, ["data"] = dataHex }, "latest" },
                ct);
            if (result is not { ValueKind: JsonValueKind.String } value || value.GetString() is not { } hex)
            {
                return ChainCallSimulationResult.Indeterminate("eth_call returned non-string result.");
            }

            if (hex is "" or "0x")
            {
                return ChainCallSimulationResult.Succeeded;
            }

            if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && hex.Length >= 66)
            {
                var decoded = HexStringToBigInteger(hex);
                return decoded.IsZero
                    ? ChainCallSimulationResult.Revert("ERC20 transfer returned false.")
                    : ChainCallSimulationResult.Succeeded;
            }

            return ChainCallSimulationResult.Succeeded;
        }
        catch (ChainRpcException ex) when (IsExecutionRevert(ex))
        {
            return ChainCallSimulationResult.Revert(ex.RpcErrorMessage ?? ex.Message);
        }
        catch (Exception ex) when (ex is ChainRpcException or HttpRequestException or JsonException)
        {
            return ChainCallSimulationResult.Indeterminate(ex.Message);
        }
    }

    private async Task<long?> ReadTransactionNonceAsync(string txHash, string? expectedSender, CancellationToken ct)
    {
        var result = await RpcAsync("eth_getTransactionByHash", new object[] { txHash }, ct);
        if (result is null || result.Value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (expectedSender != null && (!result.Value.TryGetProperty("from", out var from)
                                       || !string.Equals(from.GetString(), expectedSender, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var nonceHex = result.Value.TryGetProperty("nonce", out var nonce) ? nonce.GetString() : null;
        return nonceHex is null ? null : Convert.ToInt64(nonceHex.Substring(2), 16);
    }

    public Task<string> SendTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        CancellationToken ct = default)
        => SendTransactionAsync(privateKey, to, dataHex, valueWei, chainId, nonce, gasPriceWei: null, ct);

    public async Task<string> SendTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        BigInteger? gasPriceWei, CancellationToken ct = default)
    {
        var transaction = await PrepareTransactionAsync(privateKey, to, dataHex, valueWei, chainId, nonce, gasPriceWei, ct);
        await BroadcastTransactionAsync(transaction, ct);
        return transaction.Hash;
    }

    public Task<SignedChainTransaction> PrepareTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        CancellationToken ct = default)
        => PrepareTransactionAsync(privateKey, to, dataHex, valueWei, chainId, nonce, gasPriceWei: null, ct);

    public async Task<SignedChainTransaction> PrepareTransactionAsync(
        string privateKey, string to, string dataHex, string valueWei, long chainId, long nonce,
        BigInteger? gasPriceWei, CancellationToken ct = default)
    {
        var effectiveGasWei = gasPriceWei ?? await GetGasPriceWeiAsync(ct);
        var gasLimit = string.IsNullOrEmpty(dataHex)
            ? BscGasPricePolicy.NativeTransferGasLimit
            : BscGasPricePolicy.Erc20TransferGasLimit;

        var signer = new Nethereum.Signer.LegacyTransactionSigner();
        var keyBytes = new Nethereum.Signer.EthECKey(privateKey).GetPrivateKeyAsBytes();
        var raw = signer.SignTransaction(
            keyBytes,
            new BigInteger(chainId),
            to,
            HexStringToBigInteger(valueWei),
            new BigInteger(nonce),
            effectiveGasWei,
            new BigInteger(gasLimit),
            dataHex ?? "");

        var rawHex = raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? raw[2..] : raw;
        var hash = Nethereum.Util.Sha3Keccack.Current.CalculateHash(Convert.FromHexString(rawHex));
        return new SignedChainTransaction("0x" + Convert.ToHexStringLower(hash), "0x" + rawHex, effectiveGasWei, gasLimit);
    }

    public async Task BroadcastTransactionAsync(SignedChainTransaction transaction, CancellationToken ct = default)
    {
        try
        {
            var result = await RpcAsync("eth_sendRawTransaction", new object[] { transaction.RawHex }, ct);
            if (result is not { ValueKind: JsonValueKind.String } hash
                || !string.Equals(hash.GetString(), transaction.Hash, StringComparison.OrdinalIgnoreCase))
            {
                throw new ChainRpcException("节点未确认已签名交易的哈希，发送结果需通过回执核对。");
            }
        }
        catch (ChainRpcException ex) when (IsTxAlreadyKnown(ex))
        {
            _logger.LogDebug("节点反馈交易已在内存池中（{Hash}）：{Message}", transaction.Hash, ex.RpcErrorMessage);
        }
    }

    public async Task<decimal> GetGasPriceGweiAsync(CancellationToken ct = default)
    {
        var result = await RpcAsync("eth_gasPrice", Array.Empty<object>(), ct);
        return HexWeiToEther(result!.Value.GetString()!) * 1_000_000_000m;
    }

    public async Task<BigInteger> GetGasPriceWeiAsync(CancellationToken ct = default)
    {
        var result = await RpcAsync("eth_gasPrice", Array.Empty<object>(), ct);
        return HexStringToBigInteger(result!.Value.GetString()!);
    }

    public async Task<string> GetCodeAsync(string address, CancellationToken ct = default)
    {
        var result = await RpcAsync("eth_getCode", new object[] { address, "latest" }, ct);
        return result?.ValueKind == JsonValueKind.String ? (result.Value.GetString() ?? "0x") : "0x";
    }

    public async Task<(bool Confirmed, string Code, bool Disagreement)> VerifyDeployedCodeAsync(
        string address, CancellationToken ct = default)
    {
        var (primaryIdx, firstCode) = await GetCodeFromFirstHealthyEndpointAsync(address, ct);
        if (!BscGasPricePolicy.HasDeployedCode(firstCode))
        {
            return (false, firstCode, false);
        }

        if (_rpcEndpoints.Length >= 2)
        {
            for (var offset = 1; offset < _rpcEndpoints.Length; offset++)
            {
                var idx = (primaryIdx + offset) % _rpcEndpoints.Length;
                try
                {
                    var second = await RpcOnceAsync(_rpcEndpoints[idx], "eth_getCode", new object[] { address, "latest" }, ct);
                    var secondCode = second?.ValueKind == JsonValueKind.String ? (second.Value.GetString() ?? "0x") : "0x";
                    return BscGasPricePolicy.HasDeployedCode(secondCode)
                        ? (true, firstCode, false)
                        : (false, firstCode, true);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "eth_getCode 备用节点 #{Idx} 复核失败，尝试下一节点", idx);
                }
            }
        }

        var retryResult = await RpcOnceAsync(_rpcEndpoints[primaryIdx], "eth_getCode", new object[] { address, "latest" }, ct);
        var retryCode = retryResult?.ValueKind == JsonValueKind.String ? (retryResult.Value.GetString() ?? "0x") : "0x";
        return BscGasPricePolicy.HasDeployedCode(retryCode)
            ? (true, firstCode, false)
            : (false, firstCode, true);
    }

    private async Task<(int EndpointIdx, string Code)> GetCodeFromFirstHealthyEndpointAsync(
        string address, CancellationToken ct)
    {
        for (var attempt = 0; attempt < _rpcEndpoints.Length; attempt++)
        {
            var idx = (_rpcStart + attempt) % _rpcEndpoints.Length;
            try
            {
                var result = await RpcOnceAsync(_rpcEndpoints[idx], "eth_getCode", new object[] { address, "latest" }, ct);
                var code = result?.ValueKind == JsonValueKind.String ? (result.Value.GetString() ?? "0x") : "0x";
                return (idx, code);
            }
            catch (Exception ex) when (IsKeyWorthRotating(ex) && attempt < _rpcEndpoints.Length - 1)
            {
                _logger.LogWarning("RPC key#{Idx} 调 eth_getCode 时额度不足或认证失败，切下一把", idx);
            }
        }

        throw new InvalidOperationException("unreachable: eth_getCode 端点轮换循环必然 return 或上抛");
    }

    private async Task<JsonElement?> RpcAsync(string method, object[] parameters, CancellationToken ct)
    {
        for (var attempt = 0; attempt < _rpcEndpoints.Length; attempt++)
        {
            var idx = (_rpcStart + attempt) % _rpcEndpoints.Length;
            try
            {
                return await RpcOnceAsync(_rpcEndpoints[idx], method, parameters, ct);
            }
            catch (Exception ex) when (IsKeyWorthRotating(ex) && attempt < _rpcEndpoints.Length - 1)
            {
                _logger.LogWarning("RPC key#{Idx} 调 {Method} 时额度不足或认证失败，切下一把", idx, method);
            }
        }

        throw new InvalidOperationException("unreachable: 轮换循环必然 return 或在末次尝试时上抛");
    }

    private async Task<JsonElement?> RpcOnceAsync(string endpoint, string method, object[] parameters, CancellationToken ct)
    {
        using var content = new StringContent(
            JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["jsonrpc"] = "2.0",
                ["id"] = 1,
                ["method"] = method,
                ["params"] = parameters,
            }),
            Encoding.UTF8, "application/json");
        using var resp = await _http.PostAsync(endpoint, content, ct);
        if (IsKeyWorthRotating(resp.StatusCode))
        {
            throw new HttpRequestException($"{method}: HTTP {(int)resp.StatusCode}", null, resp.StatusCode);
        }

        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        if (root.TryGetProperty("error", out var error))
        {
            var errMessage = error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String
                ? message.GetString()
                : null;
            var isKeyError = IsQuotaOrAuthMessage(errMessage);
            int? errCode = error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("code", out var value) && value.ValueKind == JsonValueKind.Number
                && value.TryGetInt32(out var number) ? number : null;
            var codeLabel = errCode?.ToString(CultureInfo.InvariantCulture) ?? "未知";
            throw new ChainRpcException($"{method}: 节点拒绝请求（错误码 {codeLabel}）。", isKeyError, errCode, errMessage);
        }

        return root.TryGetProperty("result", out var result) ? result.Clone() : null;
    }

    internal static bool IsKeyWorthRotating(HttpStatusCode? statusCode)
    {
        return statusCode is HttpStatusCode.Unauthorized
            or HttpStatusCode.Forbidden
            or HttpStatusCode.TooManyRequests;
    }

    internal static bool IsKeyWorthRotating(Exception ex)
    {
        return ex is HttpRequestException hre && IsKeyWorthRotating(hre.StatusCode)
               || ex is ChainRpcException { IsKeyError: true };
    }

    internal static bool IsQuotaOrAuthMessage(string? message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return false;
        }

        return message.Contains("rate limit", StringComparison.OrdinalIgnoreCase)
               || message.Contains("too many requests", StringComparison.OrdinalIgnoreCase)
               || message.Contains("quota", StringComparison.OrdinalIgnoreCase)
               || message.Contains("credit", StringComparison.OrdinalIgnoreCase)
               || message.Contains("unauthorized", StringComparison.OrdinalIgnoreCase)
               || message.Contains("forbidden", StringComparison.OrdinalIgnoreCase)
               || message.Contains("invalid api key", StringComparison.OrdinalIgnoreCase)
               || message.Contains("missing api key", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsTxAlreadyKnown(Exception ex)
    {
        var msg = ex is ChainRpcException cre ? cre.RpcErrorMessage ?? cre.Message : ex.Message;
        return msg.Contains("already known", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("known transaction", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsExecutionRevert(ChainRpcException ex)
    {
        if (ex.RpcErrorCode == 3)
        {
            return true;
        }

        var msg = ex.RpcErrorMessage ?? ex.Message;
        return msg.Contains("revert", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("insufficient balance", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("exceeds balance", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("paused", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("blacklist", StringComparison.OrdinalIgnoreCase);
    }

    internal static string ToHex(long value) => "0x" + value.ToString("x");

    internal static System.Numerics.BigInteger HexStringToBigInteger(string hex)
    {
        var digits = hex.StartsWith("0x") ? hex[2..] : hex;
        if (digits.Length == 0)
        {
            return System.Numerics.BigInteger.Zero;
        }

        return System.Numerics.BigInteger.Parse("0" + digits, System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture);
    }

    internal static string ToAddress(string topic) => "0x" + topic[^40..];

    // 外部约束：JSON-RPC 数量可能有奇数个十六进制数字。修改风险：未按无符号整数完整解析会损失 uint256 精度。
    internal static string HexToDecimalString(string hex) =>
        HexStringToBigInteger(hex).ToString(CultureInfo.InvariantCulture);

    internal static decimal HexWeiToEther(string hex)
    {
        var raw = HexToDecimalString(hex);
        return decimal.Parse(raw, CultureInfo.InvariantCulture) / 1_000_000_000_000_000_000m;
    }
}

public class ChainRpcException : Exception
{
    public ChainRpcException(string message) : this(message, isKeyError: false, rpcErrorCode: null, rpcErrorMessage: null)
    {
    }

    internal ChainRpcException(string message, bool isKeyError, int? rpcErrorCode = null, string? rpcErrorMessage = null)
        : base(message)
    {
        IsKeyError = isKeyError;
        RpcErrorCode = rpcErrorCode;
        RpcErrorMessage = rpcErrorMessage;
    }

    internal bool IsKeyError { get; }
    internal int? RpcErrorCode { get; }
    internal string? RpcErrorMessage { get; }
}
