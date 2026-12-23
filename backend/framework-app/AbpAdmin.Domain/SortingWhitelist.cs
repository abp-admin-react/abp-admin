using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace AbpAdmin;

public static partial class SortingWhitelist
{
    [GeneratedRegex("^(asc|desc)$", RegexOptions.IgnoreCase)]
    private static partial Regex DirectionRegex();

    public static bool IsValid(string? sorting, IReadOnlyCollection<string> allowedFields)
    {
        if (string.IsNullOrWhiteSpace(sorting))
        {
            return true;
        }

        foreach (var rawSegment in sorting.Split(','))
        {
            var segment = rawSegment.Trim();
            if (segment.Length == 0)
            {
                return false;
            }

            var parts = segment.Split([' '], 2, StringSplitOptions.RemoveEmptyEntries);
            var fieldName = parts[0];

            var matched = false;
            foreach (var allowed in allowedFields)
            {
                if (string.Equals(allowed, fieldName, StringComparison.OrdinalIgnoreCase))
                {
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                return false;
            }

            if (parts.Length == 2 && !DirectionRegex().IsMatch(parts[1].Trim()))
            {
                return false;
            }
        }

        return true;
    }
}
