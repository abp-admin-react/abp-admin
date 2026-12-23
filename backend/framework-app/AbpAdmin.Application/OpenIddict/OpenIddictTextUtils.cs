using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace AbpAdmin.OpenIddict;

internal static class OpenIddictTextUtils
{
    public static IEnumerable<string> SplitList(string? value)
    {
        return (value ?? string.Empty)
            .Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(x => !x.IsNullOrWhiteSpace());
    }

    public static List<string> ParseJsonArray(string? json)
    {
        if (json.IsNullOrWhiteSpace())
        {
            return new List<string>();
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json!) ?? new List<string>();
        }
        catch (JsonException)
        {
            return new List<string>();
        }
    }
}
