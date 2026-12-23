using System;

namespace AbpAdmin.Ordering.Quotes;

public static class QuoteFeeMath
{
    public static bool TryComputeXMin(
        decimal settlementFloor,
        decimal fixedFee,
        decimal fixedFeeRate,
        decimal percentRate,
        out decimal? xMin,
        out string? error)
    {
        xMin = null;
        error = null;

        var denominator = (1m - fixedFeeRate) * (1m + percentRate) - 1m;
        if (denominator <= 0m)
        {
            error = "X_min denominator ((1 - f) × (1 + r) - 1) must be greater than zero.";
            return false;
        }

        var numerator = settlementFloor - (1m - fixedFeeRate) * fixedFee;
        if (numerator <= 0m)
        {
            return true;
        }

        xMin = decimal.Round(numerator / denominator, 2, MidpointRounding.ToEven);
        return true;
    }

    /// <summary>微信和支付宝以人民币报价，Stripe 使用美元，余额支付按一单位稳定币折一美元。加费后须向上取整到分，否则会少收。</summary>
    public static decimal ComputePayAmount(decimal basis, decimal percentRate, decimal fixedFee)
    {
        var raw = basis * (1m + percentRate) + fixedFee;
        return Math.Ceiling(raw * 100m) / 100m;
    }
}
