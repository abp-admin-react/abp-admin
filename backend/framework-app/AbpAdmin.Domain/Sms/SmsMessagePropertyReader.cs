using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Volo.Abp.Sms;

namespace AbpAdmin.Sms;

internal static class SmsMessagePropertyReader
{
    public static string? GetString(SmsMessage message, string key)
    {
        if (!message.Properties.TryGetValue(key, out var value) || value is null)
        {
            return null;
        }

        return value switch
        {
            string s => s,
            JsonElement je when je.ValueKind == JsonValueKind.String => je.GetString(),
            JsonElement je when je.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonElement je => je.GetRawText(),
            _ => value.ToString()
        };
    }

    public static string[]? GetStringArray(SmsMessage message, string key)
    {
        if (!message.Properties.TryGetValue(key, out var value) || value is null)
        {
            return null;
        }

        switch (value)
        {
            case string s:
                return JsonSerializer.Deserialize<string[]>(s);
            case IEnumerable<string> list:
                return list.ToArray();
            case JsonElement je when je.ValueKind == JsonValueKind.Array:
                return je.EnumerateArray().Select(x => x.GetString() ?? x.GetRawText()).ToArray();
            default:
                return JsonSerializer.Deserialize<string[]>(value.ToString()!);
        }
    }
}
