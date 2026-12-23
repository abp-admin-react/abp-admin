using System.Globalization;
using System.Threading.Tasks;
using Volo.Abp.Settings;

namespace AbpAdmin.Collection.Settings;

public static class ChainSettingReader
{
    public static async Task<int> GetScanIntervalSecondsAsync(this ISettingProvider settings) =>
        System.Math.Clamp(await settings.GetIntAsync(CollectionSettings.Chain.ScanIntervalSeconds, ChainDefaults.ScanIntervalSeconds),
            ChainDefaults.MinIntervalSeconds, ChainDefaults.MaxScanIntervalSeconds);

    public static async Task<int> GetIntAsync(this ISettingProvider settings, string key, int fallback)
    {
        var raw = await settings.GetOrNullAsync(key);
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v > 0
            ? v
            : fallback;
    }

    public static async Task<decimal> GetDecimalAsync(this ISettingProvider settings, string key, decimal fallback)
    {
        var raw = await settings.GetOrNullAsync(key);
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v >= 0
            ? v
            : fallback;
    }

    public static async Task<decimal?> GetOptionalPositiveDecimalAsync(this ISettingProvider settings, string key)
    {
        var raw = await settings.GetOrNullAsync(key);
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v > 0
            ? v
            : null;
    }
}
