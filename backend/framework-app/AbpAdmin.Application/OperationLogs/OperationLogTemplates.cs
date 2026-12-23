using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AbpAdmin.OperationLogs;

public static partial class OperationLogTemplates
{
    private static readonly object UnresolvedMarker = new();

    [GeneratedRegex(@"\{\{\s*(.*?)\s*\}\}")]
    private static partial Regex TokenRegex();

    public static async Task<string?> RenderAsync(
        string? template,
        IReadOnlyDictionary<string, object?> arguments,
        IReadOnlyDictionary<string, IOperationLogParseFunction>? functions = null,
        object? returnValue = null,
        string? errorMessage = null,
        string? type = null,
        string? subType = null)
    {
        if (template == null)
        {
            return null;
        }

        var result = new StringBuilder(template.Length);
        var lastCopied = 0;
        foreach (var match in TokenRegex().Matches(template).Cast<Match>())
        {
            result.Append(template, lastCopied, match.Index - lastCopied);
            result.Append(await EvaluateAsync(
                match.Groups[1].Value,
                match.Value,
                arguments,
                functions,
                returnValue,
                errorMessage,
                type,
                subType));
            lastCopied = match.Index + match.Length;
        }

        result.Append(template, lastCopied, template.Length - lastCopied);
        return result.ToString();
    }

    private static async Task<string> EvaluateAsync(
        string token,
        string rawToken,
        IReadOnlyDictionary<string, object?> arguments,
        IReadOnlyDictionary<string, IOperationLogParseFunction>? functions,
        object? returnValue,
        string? errorMessage,
        string? type,
        string? subType)
    {
        if (functions != null && token.EndsWith(")", StringComparison.Ordinal) && token.Contains('('))
        {
            var openIndex = token.IndexOf('(');
            var functionName = token[..openIndex].Trim();
            if (TryFindFunction(functions, functionName, out var function))
            {
                var argumentPath = token[(openIndex + 1)..^1].Trim();
                var argumentValue = ResolvePath(argumentPath, arguments, returnValue);
                if (argumentValue == UnresolvedMarker)
                {
                    return rawToken;
                }

                try
                {
                    return await function.ResolveAsync(argumentValue) ?? "";
                }
                catch
                {
                    return rawToken;
                }
            }
        }

        if (token.StartsWith("_diff(", StringComparison.OrdinalIgnoreCase) && token.EndsWith(")", StringComparison.Ordinal))
        {
            var inner = token["_diff(".Length..^1];
            var comma = inner.IndexOf(',');
            if (comma > 0)
            {
                var oldValue = ResolvePath(inner[..comma].Trim(), arguments, returnValue);
                var newValue = ResolvePath(inner[(comma + 1)..].Trim(), arguments, returnValue);
                if (oldValue == UnresolvedMarker || newValue == UnresolvedMarker)
                {
                    return rawToken;
                }

                return OperationLogDiffer.Diff(oldValue, newValue) ?? "（无变化）";
            }
        }

        object? value;
        if (string.Equals(token, "_error", StringComparison.OrdinalIgnoreCase))
        {
            value = errorMessage;
        }
        else if (string.Equals(token, "_type", StringComparison.OrdinalIgnoreCase))
        {
            value = type;
        }
        else if (string.Equals(token, "_subType", StringComparison.OrdinalIgnoreCase))
        {
            value = subType;
        }
        else
        {
            value = ResolvePath(token, arguments, returnValue);
            if (value == UnresolvedMarker)
            {
                return rawToken;
            }
        }

        return OperationLogDiffer.FormatValue(value) ?? "";
    }

    private static bool TryFindFunction(
        IReadOnlyDictionary<string, IOperationLogParseFunction> functions,
        string name,
        out IOperationLogParseFunction function)
    {
        foreach (var pair in functions)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                function = pair.Value;
                return true;
            }
        }

        function = null!;
        return false;
    }

    private static bool TryFindKeyInsensitive(IReadOnlyDictionary<string, object?> source, string key, out object? value)
    {
        foreach (var pair in source)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = pair.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    private static object? ResolvePath(string path, IReadOnlyDictionary<string, object?> arguments, object? returnValue)
    {
        var segments = path.Split('.');
        var root = segments[0];

        object? current;
        if (string.Equals(root, "_ret", StringComparison.OrdinalIgnoreCase))
        {
            current = returnValue;
        }
        else if (TryFindKeyInsensitive(arguments, root, out var argValue))
        {
            current = argValue;
        }
        else if (OperationLogScope.TryGet(root, out var scopeValue))
        {
            current = scopeValue;
        }
        else
        {
            return UnresolvedMarker;
        }

        foreach (var segment in segments.Skip(1))
        {
            if (current == null)
            {
                return null;
            }

            var property = current.GetType().GetProperty(
                segment,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            current = property?.GetValue(current);
        }

        return current;
    }
}
