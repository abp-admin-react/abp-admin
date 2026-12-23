using System;
using System.Collections.Generic;
using System.Threading;

namespace AbpAdmin.OperationLogs;

public static class OperationLogScope
{
    private static readonly AsyncLocal<Dictionary<string, object?>?> Current = new();

    public static IDictionary<string, object?> Begin()
    {
        return Current.Value ??= new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
    }

    public static void Set(string key, object? value)
    {
        var variables = Current.Value;
        if (variables != null)
        {
            variables[key] = value;
        }
    }

    public static bool TryGet(string key, out object? value)
    {
        value = null;
        return Current.Value != null && Current.Value.TryGetValue(key, out value);
    }
}
