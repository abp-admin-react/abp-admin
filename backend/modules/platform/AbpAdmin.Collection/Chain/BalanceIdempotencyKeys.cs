using System;

namespace AbpAdmin.Collection.Chain;

public static class BalanceIdempotencyKeys
{
    public static string ForDepositOrder(Guid depositOrderId) => depositOrderId.ToString("D");

    public static bool TryParseDepositOrder(string? idempotencyKey, out Guid depositOrderId)
        => Guid.TryParseExact(idempotencyKey, "D", out depositOrderId);

    public static string ForWithdrawOrder(Guid withdrawOrderId, string action)
        => $"W:{withdrawOrderId:N}:{action}";
}
