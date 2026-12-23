using System;
using System.Globalization;
using System.Numerics;

namespace AbpAdmin.Collection.Chain;

public static class BscGasPricePolicy
{
    /// <summary>乘性抬价最大档数（每档 ×1.25）。超过后仅叠加 wei，避免打油金额失控。</summary>
    public const int MaxBumpSteps = 8;

    public const int BumpFactorNum = 5;

    public const int BumpFactorDen = 4;

    public const int ReplacePriceBumpPercent = 10;

    public const int NativeTransferGasLimit = 21_000;

    public const int Erc20TransferGasLimit = 100_000;

    private static readonly BigInteger WeiPerEther = BigInteger.Parse("1000000000000000000", CultureInfo.InvariantCulture);

    public static BigInteger ApplyBump(BigInteger networkWei, int bumpSteps)
    {
        if (networkWei < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(networkWei), "networkWei cannot be negative.");
        }

        if (bumpSteps <= 0)
        {
            return networkWei;
        }

        var multSteps = Math.Min(bumpSteps, MaxBumpSteps);
        var wei = networkWei;
        for (var i = 0; i < multSteps; i++)
        {
            wei = wei * BumpFactorNum / BumpFactorDen;
        }

        wei += bumpSteps;
        if (wei <= networkWei)
        {
            wei = networkWei + bumpSteps;
        }

        return wei;
    }

    public static BigInteger ReplacementGasWei(BigInteger desiredWei, BigInteger previousGasWei)
    {
        if (previousGasWei <= 0)
        {
            return desiredWei;
        }

        var minReplace = previousGasWei * (100 + ReplacePriceBumpPercent) / 100 + 1;
        return desiredWei >= minReplace ? desiredWei : minReplace;
    }

    public static BigInteger FuelBudgetGasPriceWei(BigInteger networkWei) => ApplyBump(networkWei, MaxBumpSteps);

    public static BigInteger RequiredSweepGasWei(
        BigInteger networkGasWei, int committedBumpSteps, BigInteger previousSweepGasWei, bool isReplacement)
    {
        var targetStep = isReplacement ? committedBumpSteps + 1 : committedBumpSteps;
        var desired = ApplyBump(networkGasWei, targetStep);
        return isReplacement ? ReplacementGasWei(desired, previousSweepGasWei) : desired;
    }

    public static BigInteger ComputeDeltaFuelWei(
        BigInteger networkGasWei, BigInteger requiredSweepGasWei, BigInteger currentAddressBnbWei, BigInteger minimumFuelWei)
    {
        var baseBudgetGasWei = FuelBudgetGasPriceWei(networkGasWei);
        var effectiveBudgetGasWei = requiredSweepGasWei > baseBudgetGasWei ? requiredSweepGasWei : baseBudgetGasWei;
        var targetBalanceWei = effectiveBudgetGasWei * Erc20TransferGasLimit * 3 / 2;
        var deficitWei = targetBalanceWei > currentAddressBnbWei ? targetBalanceWei - currentAddressBnbWei : BigInteger.Zero;
        return deficitWei > minimumFuelWei ? deficitWei : minimumFuelWei;
    }

    public static BigInteger CapToAffordable(BigInteger desiredGasPriceWei, BigInteger balanceWei, int gasLimit)
    {
        if (gasLimit <= 0 || balanceWei <= 0)
        {
            return BigInteger.Zero;
        }

        var maxAffordable = balanceWei / gasLimit;
        if (maxAffordable <= 0)
        {
            return BigInteger.Zero;
        }

        return desiredGasPriceWei > maxAffordable ? maxAffordable : desiredGasPriceWei;
    }

    public static BigInteger EtherToWei(decimal ether)
    {
        if (ether <= 0m)
        {
            return BigInteger.Zero;
        }

        var scaled = decimal.Truncate(ether * 1_000_000_000_000_000_000m);
        return new BigInteger(scaled);
    }

    public static decimal WeiToEther(BigInteger wei)
    {
        if (wei <= 0)
        {
            return 0m;
        }

        var whole = BigInteger.DivRem(wei, WeiPerEther, out var rem);
        return (decimal)whole + (decimal)rem / 1_000_000_000_000_000_000m;
    }

    public static BigInteger GweiToWei(decimal gwei)
    {
        if (gwei <= 0m)
        {
            return BigInteger.Zero;
        }

        var scaled = decimal.Truncate(gwei * 1_000_000_000m);
        return new BigInteger(scaled);
    }

    public static BigInteger ParseWeiOrZero(string? decimalWei)
    {
        return BigInteger.TryParse(decimalWei, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            && value > 0
            ? value
            : BigInteger.Zero;
    }

    public static bool HasDeployedCode(string? codeHex)
    {
        if (string.IsNullOrWhiteSpace(codeHex))
        {
            return false;
        }

        var trimmed = codeHex.Trim();
        if (!trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var span = trimmed.AsSpan(2);
        if (span.Length < 2 || (span.Length & 1) != 0)
        {
            return false;
        }

        var hasNonZero = false;
        foreach (var ch in span)
        {
            if (!Uri.IsHexDigit(ch))
            {
                return false;
            }

            if (ch != '0')
            {
                hasNonZero = true;
            }
        }

        return hasNonZero;
    }
}
