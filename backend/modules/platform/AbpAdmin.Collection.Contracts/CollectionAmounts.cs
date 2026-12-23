using System;
using System.Globalization;

namespace AbpAdmin.Collection.Contracts;

/// <summary>稳定币可有 18 位小数，JSON 数字可能丢失精度。API 和进程内事件共用十进制字符串，避免转发时舍入。</summary>
public static class CollectionAmounts
{
    public const int Scale = 18;

    /// <summary>校验写入或核对资金事实的原文。尾零不影响金额，超出币种小数位的非零数字不能舍入。</summary>
    public static bool TryParsePositiveExact(string? text, CollectionCurrency currency, out decimal value)
    {
        value = 0m;
        var scale = currency switch
        {
            CollectionCurrency.Cny or CollectionCurrency.Usd => 2,
            CollectionCurrency.Usdc or CollectionCurrency.Usdt => Scale,
            _ => -1,
        };
        if (scale < 0 || string.IsNullOrWhiteSpace(text)) return false;

        var input = text.AsSpan().Trim();
        var separator = input.IndexOf('.');
        if (separator >= 0 && input[(separator + 1)..].TrimEnd('0').Length > scale) return false;
        return decimal.TryParse(input, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                   CultureInfo.InvariantCulture, out value) && IsPositiveStorageAmount(value);
    }

    public static bool IsPositiveStorageAmount(decimal amount) =>
        amount > 0m && amount < 10_000_000_000m && decimal.Round(amount, Scale) == amount;

    public static bool TryParse(string? text, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        text = text.Trim();
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        value = decimal.Round(parsed, Scale, MidpointRounding.ToEven);
        return true;
    }

    public static decimal Parse(string? text)
    {
        if (!TryParse(text, out var value))
        {
            throw new Volo.Abp.BusinessException(CollectionErrorCodes.InvalidAmount)
                .WithData("Amount", text ?? "(null)");
        }

        return value;
    }

    public static string Format(decimal value)
    {
        value = decimal.Round(value, Scale, MidpointRounding.ToEven);
        var text = value.ToString("0." + new string('#', Scale), CultureInfo.InvariantCulture);
        return text;
    }

    public static string? FormatNullable(decimal? value) => value.HasValue ? Format(value.Value) : null;
}
