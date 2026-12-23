using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Data;
using AbpAdmin.Collection.Entities;
using Microsoft.EntityFrameworkCore;

namespace AbpAdmin.Collection.Chain;

internal static class ChainTxSlotCoordinator
{
    internal static Task LockAccountSlotAsync(
        CollectionDbContext db, Guid networkId, string senderAddress, CancellationToken ct)
    {
        var key = $"{networkId:N}:{senderAddress.ToLowerInvariant()}";
        return db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtext('Collection:AccountSlot'), hashtext({key}))", ct);
    }

    internal static async Task<long> AllocateSerialNonceAsync(
        CollectionDbContext db,
        Guid networkId,
        string networkName,
        string senderAddress,
        long chainLatestNonce,
        long chainPendingNonce,
        CancellationToken ct)
    {
        var normalized = senderAddress.ToLowerInvariant();
        var maxOpenAttempt = await db.ChainTxAttempts.AsNoTracking()
            .Where(a => a.NetworkId == networkId
                        && a.SenderAddress == normalized
                        && (a.Status == ChainTxAttemptStatus.Signed || a.Status == ChainTxAttemptStatus.Broadcasted))
            .MaxAsync(a => (long?)a.Nonce, ct);

        var maxBroadcastingOrder = await db.WithdrawOrders.AsNoTracking()
            .Where(o => o.NetworkName == networkName
                        && o.BroadcastSenderAddress == normalized
                        && o.Status == WithdrawStatus.Broadcasting
                        && o.NonceUsed != null)
            .MaxAsync(o => o.NonceUsed, ct);

        var dbNext = Math.Max(
            maxOpenAttempt.HasValue ? maxOpenAttempt.Value + 1 : 0L,
            maxBroadcastingOrder.HasValue ? maxBroadcastingOrder.Value + 1 : 0L);

        var chainFloor = Math.Max(chainLatestNonce, chainPendingNonce);
        return Math.Max(chainFloor, dbNext);
    }

    internal static Task<List<ColChainTxAttempt>> LoadSlotAttemptsAsync(
        CollectionDbContext db,
        Guid networkId,
        ChainTxPurpose purpose,
        Guid refId,
        long nonce,
        CancellationToken ct)
    {
        return db.ChainTxAttempts.AsNoTracking()
            .Where(a => a.NetworkId == networkId
                        && a.Purpose == purpose
                        && a.RefId == refId
                        && a.Nonce == nonce)
            .OrderByDescending(a => a.AttemptNo)
            .ToListAsync(ct);
    }

    internal static async Task MarkSlotSettledAsync(
        CollectionDbContext db,
        Guid networkId,
        ChainTxPurpose purpose,
        Guid refId,
        long? nonce,
        string winningHash,
        ChainTxAttemptStatus winnerStatus,
        CancellationToken ct)
    {
        var normalizedWinner = winningHash.ToLowerInvariant();
        await db.ChainTxAttempts
            .Where(a => a.NetworkId == networkId && a.TxHash == normalizedWinner)
            .ExecuteUpdateAsync(s => s
                .SetProperty(a => a.Status, winnerStatus)
                .SetProperty(a => a.RawSignedTx, (string?)null), ct);

        var siblings = db.ChainTxAttempts.Where(a =>
            a.NetworkId == networkId
            && a.Purpose == purpose
            && a.RefId == refId
            && a.TxHash != normalizedWinner
            && a.Status != ChainTxAttemptStatus.Rejected);
        if (nonce.HasValue)
        {
            var n = nonce.Value;
            siblings = siblings.Where(a => a.Nonce == n);
        }

        await siblings.ExecuteUpdateAsync(s => s
            .SetProperty(a => a.Status, ChainTxAttemptStatus.Replaced)
            .SetProperty(a => a.RawSignedTx, (string?)null), ct);
    }

    internal static bool IsDeterministicTxRejection(Exception ex)
    {
        if (ex is not ChainRpcException cre)
        {
            return false;
        }

        var msg = cre.RpcErrorMessage ?? cre.Message;
        if (string.IsNullOrEmpty(msg))
        {
            return false;
        }

        return msg.Contains("underpriced", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("nonce too low", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("insufficient funds", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("intrinsic gas too low", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("gas too low", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("invalid sender", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("oversized data", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("exceeds block gas limit", StringComparison.OrdinalIgnoreCase);
    }
}
