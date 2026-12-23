using System.Linq;
using System.Text.RegularExpressions;

namespace AbpAdmin.Desensitization;

public static class StringMasker
{
    public static string? Mask(string? origin, MaskedAttribute spec)
    {
        if (string.IsNullOrEmpty(origin))
        {
            return origin;
        }

        return spec.Kind switch
        {
            MaskKindEnum.Mobile => Slider(origin, 3, 4, "*"),
            MaskKindEnum.Email => Email(origin),
            MaskKindEnum.IdCard => Slider(origin, 6, 2, "*"),
            MaskKindEnum.BankCard => Slider(origin, 6, 2, "*"),
            MaskKindEnum.FixedPhone => Slider(origin, 4, 2, "*"),
            MaskKindEnum.ChineseName => Slider(origin, 1, 0, "*"),
            MaskKindEnum.Password => Slider(origin, 0, 0, "*"),
            _ => MaskCustom(origin, spec),
        };
    }

    private static string MaskCustom(string origin, MaskedAttribute spec)
    {
        if (!string.IsNullOrEmpty(spec.Pattern))
        {
            return Regex.Replace(origin, spec.Pattern, string.IsNullOrEmpty(spec.RegexReplacer) ? "******" : spec.RegexReplacer);
        }

        return Slider(origin, spec.PrefixKeep, spec.SuffixKeep, spec.Replacer);
    }

    public static string Slider(string origin, int prefixKeep, int suffixKeep, string replacer)
    {
        if (string.IsNullOrEmpty(origin))
        {
            return origin;
        }

        replacer = string.IsNullOrEmpty(replacer) ? "*" : replacer;

        var interval = origin.Length - prefixKeep - suffixKeep;
        if (interval <= 0)
        {
            return BuildReplacer(replacer, origin.Length);
        }

        return origin[..prefixKeep]
            + BuildReplacer(replacer, interval)
            + origin[(prefixKeep + interval)..];
    }

    public static string Email(string origin)
    {
        var atIndex = origin.IndexOf('@');
        if (atIndex <= 0)
        {
            return Slider(origin, 1, 0, "*");
        }

        var local = origin[..atIndex];
        return local[0] + "****" + origin[atIndex..];
    }

    private static string BuildReplacer(string replacer, int length)
    {
        if (replacer.Length == 1)
        {
            return new string(replacer[0], length);
        }

        return string.Concat(Enumerable.Repeat(replacer, length));
    }
}
